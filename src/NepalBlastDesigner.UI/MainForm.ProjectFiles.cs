using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Engine;

namespace NepalBlastDesigner.UI;

/// <summary>Project files: open, save, autosave, recovery, and the questions before work is discarded.</summary>
public sealed partial class MainForm
{
    private readonly AutosaveStore _autosave = new(AppPaths.AutosaveFolder);
    private ProjectFileLock? _projectLock;
    /// <summary>Write time of the project file when this form last read or wrote it.</summary>
    private DateTime? _projectFileStamp;
    /// <summary>File name offered by Save when the open round has no project file of its own (a copy, a recovered round).</summary>
    private string? _suggestedFileName;

    /// <summary>Set by the smokes to answer a question. Null = the unattended default.</summary>
    internal Func<string, DialogResult?>? PromptAnswer { get; set; }
    /// <summary>Keys of the questions asked, for the smokes.</summary>
    internal readonly List<string> PromptLog = [];

    /// <summary>Every question that protects the user's work goes through here, so a smoke can prove it is asked.</summary>
    private DialogResult Ask(string key, string text, string title, MessageBoxButtons buttons, DialogResult unattended, MessageBoxIcon icon = MessageBoxIcon.Warning)
    {
        PromptLog.Add(key);
        if (PromptAnswer?.Invoke(key) is { } answer) return answer;
        return UnattendedMode ? unattended : MessageBox.Show(this, text, title, buttons, icon);
    }

    private Task SaveProjectAsync() => RunCommandAsync("Save Project", () => SaveProjectCoreAsync(saveAs: false));

    private Task SaveProjectAsAsync() => RunCommandAsync("Save Project As", () => SaveProjectCoreAsync(saveAs: true));

    private async Task SaveProjectCoreAsync(bool saveAs)
    {
        _input = ReadInput();
        string? targetPath = saveAs ? null : _projectPath;
        if (targetPath is null)
        {
            using SaveFileDialog dialog = new()
            {
                Filter = $"{Branding.ProductName} Project (*.nbdproj)|*.nbdproj",
                FileName = _projectPath is not null
                    ? Path.GetFileName(_projectPath)
                    : _suggestedFileName ?? SafeFileName(_input.ProjectName) + ".nbdproj"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            targetPath = dialog.FileName;
        }

        await SaveToAsync(targetPath).ConfigureAwait(true);
    }

    /// <summary>Writes the project to <paramref name="targetPath"/> and makes that the open project.</summary>
    private async Task SaveToAsync(string targetPath)
    {
        ProjectFileLock? acquired = null;
        if (_projectLock is null || !_projectLock.IsFor(targetPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(targetPath))!);
            acquired = ProjectFileLock.TryAcquire(targetPath, out ProjectLockOwner? owner)
                ?? throw new IOException($"{Path.GetFileName(targetPath)} is open elsewhere ({owner?.ToString() ?? "another program"}). Nothing was saved. Use Save As with another name.");
        }

        try
        {
            if (_projectPath == targetPath && _projectFileStamp is { } stamp && File.Exists(targetPath) &&
                File.GetLastWriteTimeUtc(targetPath) != stamp &&
                Ask("file-changed-on-disk", $"{Path.GetFileName(targetPath)} was changed by another program since you opened it.\n\nOverwrite it with your version?",
                    "Save Project", MessageBoxButtons.YesNo, DialogResult.No) != DialogResult.Yes)
            {
                _statusText.Text = "Not saved: the project file was changed by another program. Use Save As to keep both.";
                acquired?.Dispose();
                return;
            }

            await WriteProjectPairAsync(targetPath, BuildProjectDocument()).ConfigureAwait(true);
        }
        catch
        {
            acquired?.Dispose();
            throw;
        }

        if (acquired is not null)
        {
            _projectLock?.Dispose();
            _projectLock = acquired;
        }
        _projectPath = targetPath;
        _projectFileStamp = File.GetLastWriteTimeUtc(targetPath);
        _suggestedFileName = null;
        _isDirty = false;
        UserPreferences.AddRecentProject(targetPath);
        UpdateTitle();
        DiscardAutosave();
        _statusText.Text = $"Saved {Path.GetFileName(_projectPath)} and {Path.GetFileName(Path.ChangeExtension(targetPath, ".nbddb"))}";
    }

    /// <summary>The form no longer works on a project file: release the lock and forget the path.</summary>
    private void DetachProjectFile(string? suggestedFileName = null)
    {
        _projectLock?.Dispose();
        _projectLock = null;
        _projectPath = null;
        _projectFileStamp = null;
        _suggestedFileName = suggestedFileName;
        DiscardAutosave();
    }

    /// <summary>The work in the form is saved or given up, so its autosave must not be offered later.</summary>
    private void DiscardAutosave()
    {
        try
        {
            _autosave.Discard();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CrashLog.Write(ex); // it is offered again at the next start; the user can delete it there
        }
    }

    private async Task RunCommandAsync(string title, Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            ReportCommandFailure(title, ex);
        }
    }

    private void RunCommand(string title, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            ReportCommandFailure(title, ex);
        }
    }

    /// <summary>Logs the failure and tells the user. _isDirty is left as it was. Unattended runs rethrow.</summary>
    private void ReportCommandFailure(string title, Exception ex, string? headline = null)
    {
        CrashLog.Write(ex); // never throws
        if (UnattendedMode) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex).Throw();
        _statusText.Text = $"{title} failed: {ex.Message}";
        MessageBox.Show(this, $"{headline ?? title + " failed."}\n\n{ex.Message}", title,
            MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private Task OpenProjectAsync() => RunCommandAsync("Open Project", OpenProjectCoreAsync);

    private async Task OpenProjectCoreAsync()
    {
        if (!await ConfirmContinueWithUnsavedChanges().ConfigureAwait(true)) return;
        using OpenFileDialog dialog = new()
        {
            Filter = $"{Branding.ProductName} Project (*.nbdproj;*.nbddb)|*.nbdproj;*.nbddb|Project JSON (*.nbdproj)|*.nbdproj|SQLite Database (*.nbddb)|*.nbddb"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        await LoadProjectFileAsync(dialog.FileName).ConfigureAwait(true);
    }

    private Task OpenAutosaveRecoveryAsync() => RunCommandAsync("Recover Unsaved Work", () => OpenRecoveryAsync(atStart: false));

    /// <summary>Offers the autosaves of sessions that ended without a save. At start-up only when there is one.</summary>
    internal async Task OpenRecoveryAsync(bool atStart)
    {
        List<RecoverableRound> rounds = [.. _autosave.FindRecoverable()];
        if (!atStart) rounds.AddRange(AutosaveStore.FindLegacy(AppPaths.LegacyAutosaveFolder));
        if (rounds.Count == 0)
        {
            if (atStart) return;
            _statusText.Text = "There is no unsaved work to recover.";
            if (!UnattendedMode)
                MessageBox.Show(this, "There is no unsaved work to recover.", "Recover Unsaved Work", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        RecoverableRound? chosen;
        PromptLog.Add("recover");
        if (UnattendedMode)
        {
            chosen = PromptAnswer?.Invoke("recover") == DialogResult.Yes ? rounds[0] : null;
        }
        else
        {
            using RecoveryDialog dialog = new(rounds);
            dialog.ShowDialog(this);
            chosen = dialog.Selected;
        }
        if (chosen is null) return;
        if (!await ConfirmContinueWithUnsavedChanges().ConfigureAwait(true)) return;
        if (!await OpenFileAsync(chosen.ProjectFile, asCopy: true).ConfigureAwait(true)) return;

        _suggestedFileName = chosen.OriginalPath is null ? null : Path.GetFileName(chosen.OriginalPath);
        _isDirty = true;
        UpdateTitle();
        // Own the recovered round before the old copy goes, so there is no moment without one on disk.
        await _autosave.SaveAsync(BuildProjectDocument(), chosen.OriginalPath).ConfigureAwait(true);
        AutosaveStore.Delete(chosen);
        _statusText.Text = $"Recovered unsaved work of {chosen.SavedAt:yyyy-MM-dd HH:mm}. Save it to keep it.";
    }

    private Task<bool> LoadProjectFileAsync(string fileName) =>
        // DAT-4: a .nbddb is the database copy of a project. Opening it never takes over the .nbdproj beside it.
        OpenFileAsync(fileName, asCopy: Path.GetExtension(fileName).Equals(".nbddb", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Opens a project file. <paramref name="asCopy"/>: the round is loaded without taking the file over, so Save asks
    /// for a name. Returns false, with the open round untouched, when the file cannot be read or the user declines.
    /// </summary>
    private async Task<bool> OpenFileAsync(string fileName, bool asCopy)
    {
        ProjectFileLock? acquired = null;
        if (!asCopy && (_projectLock is null || !_projectLock.IsFor(fileName)) && File.Exists(fileName))
        {
            acquired = ProjectFileLock.TryAcquire(fileName, out ProjectLockOwner? owner);
            if (acquired is null)
            {
                if (Ask("project-locked", $"{Path.GetFileName(fileName)} is already open:\n{owner?.ToString() ?? "in another program"}\n\nOpen a copy? Save will then ask for another file name.",
                        "Open Project", MessageBoxButtons.YesNo, DialogResult.No) != DialogResult.Yes) return false;
                asCopy = true;
            }
        }

        ProjectDocument document;
        DateTime? stamp = null;
        string? damagedNote = null; // DAT-7: a .nbddb that failed its integrity check was read, not changed
        try
        {
            if (File.Exists(fileName)) stamp = File.GetLastWriteTimeUtc(fileName);
            if (Path.GetExtension(fileName).Equals(".nbddb", StringComparison.OrdinalIgnoreCase))
            {
                SqliteProjectDatabase sqlite = new(fileName);
                document = await sqlite.LoadDocumentAsync().ConfigureAwait(true);
                damagedNote = sqlite.ReadOnlyReason;
                if (damagedNote is not null) asCopy = true;
            }
            else document = await new LocalProjectStore().LoadProjectAsync(fileName).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            acquired?.Dispose();
            string backup = fileName + ".bak";
            if (ex is System.Text.Json.JsonException && File.Exists(backup) &&
                Ask("open-backup", $"{Path.GetFileName(fileName)} is damaged and cannot be read.\n\nOpen the previous version, saved {File.GetLastWriteTime(backup):yyyy-MM-dd HH:mm}? Save will then ask for a file name.",
                    "Open Project", MessageBoxButtons.YesNo, DialogResult.No) == DialogResult.Yes)
            {
                CrashLog.Write(ex);
                if (!await OpenFileAsync(backup, asCopy: true).ConfigureAwait(true)) return false;
                _suggestedFileName = Path.GetFileNameWithoutExtension(fileName) + "_restored.nbdproj";
                return true;
            }
            ReportCommandFailure("Open Project", ex, $"Could not open project file:\n{fileName}");
            return false;
        }

        string note;
        if (asCopy)
        {
            DetachProjectFile(Path.GetFileNameWithoutExtension(fileName) + "_copy.nbdproj");
            note = " as a copy. Save asks for a project file name.";
        }
        else
        {
            if (acquired is not null)
            {
                _projectLock?.Dispose();
                _projectLock = acquired;
            }
            _projectPath = fileName;
            _projectFileStamp = stamp;
            _suggestedFileName = null;
            UserPreferences.AddRecentProject(fileName);
            DiscardAutosave();
            note = await RebuildMissingDatabaseAsync(fileName, document).ConfigureAwait(true);
        }
        _suppressDirty = true;
        _design = document.Designs.LastOrDefault();
        // DAT-1: the stored input (may be newer than the design's, or exist before any Compute) wins;
        // files before version 1.5 fall back to the saved design's input.
        _input = document.Input ?? _design?.Input ?? new DesignInput { ProjectName = document.Project.ProjectName, TunnelName = document.Project.TunnelName };
        _designSnapshots = document.DesignSnapshots.ToList();
        // Migration for pre-V4 projects: a saved computed design proves the five input groups
        // had been supplied, so do not force users to re-acknowledge every dialog on open.
        if (_design is not null && !_input.SectionDefinitionConfirmed && !_input.RockMassQualityConfirmed &&
            !_input.DrillingDetailsConfirmed && !_input.ExplosiveDetailsConfirmed && !_input.FiringDetailsConfirmed)
        {
            _input.SectionDefinitionConfirmed = true;
            _input.RockMassQualityConfirmed = true;
            _input.DrillingDetailsConfirmed = true;
            _input.ExplosiveDetailsConfirmed = true;
            _input.FiringDetailsConfirmed = true;
            _input.RockMassQualityClass = BlastabilityMapper.ResolveRockClass(_input);
        }
        _projectSettings = document.Project.Settings ?? new ProjectSettings();
        if (_design is not null) _design.RequiresApproval = _projectSettings.RequireEngineerApprovalForExports;
        _fieldResults.Clear();
        _fieldResults.AddRange(document.FieldResults);
        _calibrationSuggestions.Clear();
        _calibrationSuggestions.AddRange(document.CalibrationSuggestions);
        _explosiveProducts.Clear();
        // DAT-6: the pickers show the library (shipped + user rows); rows only the project holds are added after them.
        // The design itself uses the saved snapshot in its input, never the library row.
        _explosiveProducts.AddRange(LibraryPlusProjectRows(document.ExplosiveProducts));
        _nepalRockUnits.Clear();
        _nepalRockUnits.AddRange(document.NepalRockUnits.Count > 0 ? document.NepalRockUnits : StartupRockUnits());
        RefreshExplosiveLibrary();
        RefreshNepalRockList();
        ClearUndoRedo();
        _canvas.LoadConstructionEntities(document.ConstructionEntities);
        FillConstructionSchedule();
        ApplyInputToFields(_input);
        if (_design is not null)
        {
            _canvas.LoadDesign(_design);
            ApplyCartridgeCountDefault(_design);
            UpdateHoleCountStrip();
            FillSchedule(_design);
            FillBlastParameterSchedule(_design);
            FillChargingSummary(_design);
            FillZoneOutputDetails(_design);
            FillDelaySequence(_design);
            FillSummary(_design);
            FillWarnings(_design);
            FillEstimate(_design);
            UpdateReportPreview(_design);
        }
        else
        {
            _canvas.LoadDesign(null);
            UpdateHoleCountStrip();
            ClearDesignTables();
            _selectedHole = null;
        }
        RefreshFieldResults();
        FillIntelligence();
        UpdateModelTree();
        _suppressDirty = false;
        _isDirty = false;
        _designStale = document.DesignIsStale && _design is not null;
        _outputPage.SetStale(_designStale);
        RefreshComputeState();
        _statusText.Text = $"Opened {Path.GetFileName(fileName)}{note}";
        ShowLibraryDriftNotes(); // DAT-6: a changed library row is shown, never applied
        if (damagedNote is not null)
        {
            CrashLog.Write(new InvalidDataException(damagedNote));
            _statusText.Text = damagedNote;
            if (!UnattendedMode) MessageBox.Show(this, damagedNote, "Open Project", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return true;
    }

    /// <summary>DAT-4: the .nbddb beside a project is written from the project file. When it is missing it is rebuilt, and the user is told.</summary>
    private static async Task<string> RebuildMissingDatabaseAsync(string projectPath, ProjectDocument document)
    {
        string database = Path.ChangeExtension(projectPath, ".nbddb");
        if (File.Exists(database)) return "";
        try
        {
            await new SqliteProjectDatabase(database).SaveDocumentAsync(document).ConfigureAwait(true);
            return $". {Path.GetFileName(database)} was missing and was rebuilt from the project file.";
        }
        catch (Exception ex) // the project itself is open; a database that cannot be written must not close it
        {
            CrashLog.Write(ex);
            return $". {Path.GetFileName(database)} is missing and could not be rebuilt: {ex.Message}";
        }
    }

    private async Task AutosaveAsync()
    {
        if (!_isDirty || _autosaveInProgress) return;
        _autosaveInProgress = true;
        try
        {
            _input = ReadInput();
            await _autosave.SaveAsync(BuildProjectDocument(), _projectPath).ConfigureAwait(true);
            if (!_isDirty) DiscardAutosave(); // saved while the autosave was being written
            _lastAutosaveAt = DateTime.Now;
            _statusText.Text = $"Autosaved recovery copy at {_lastAutosaveAt:HH:mm}";
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            _statusText.Text = $"Autosave failed: {ex.Message}";
        }
        finally
        {
            _autosaveInProgress = false;
        }
    }

    /// <summary>Called before the program ends after an unexpected error. Returns true when the round is on disk.</summary>
    internal bool TryEmergencyAutosave()
    {
        if (!_isDirty) return true;
        try
        {
            _input = ReadInput();
            ProjectDocument document = BuildProjectDocument();
            string? path = _projectPath;
            Task.Run(() => _autosave.SaveAsync(document, path)).GetAwaiter().GetResult();
            _autosave.Dispose(); // the session is over: the next start offers this round
            return true;
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            return false;
        }
    }

    private async Task WriteProjectPairAsync(string projectPath, ProjectDocument document)
    {
        await new LocalProjectStore().SaveProjectAsync(projectPath, document).ConfigureAwait(true);
        string sqlitePath = Path.ChangeExtension(projectPath, ".nbddb");
        await new SqliteProjectDatabase(sqlitePath).SaveDocumentAsync(document).ConfigureAwait(true);
    }

    private async Task<bool> ConfirmContinueWithUnsavedChanges()
    {
        if (!_isDirty) return true;

        DialogResult result = Ask("unsaved-changes", "This project has unsaved changes. Save before continuing?",
            "Unsaved Changes", MessageBoxButtons.YesNoCancel, DialogResult.Yes);
        if (result == DialogResult.Cancel) return false;
        if (result == DialogResult.No) return true;

        // SaveProjectAsync reports its own failure and leaves _isDirty set, so a failed or cancelled save aborts.
        await SaveProjectAsync().ConfigureAwait(true);
        return !_isDirty;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_closeConfirmed || !_isDirty)
        {
            _autosaveTimer.Stop();
            DetachProjectFile();
            base.OnFormClosing(e);
            return;
        }

        e.Cancel = true;
        if (!_closePromptOpen) ConfirmAndCloseAsync();
    }

    private async void ConfirmAndCloseAsync()
    {
        _closePromptOpen = true;
        try
        {
            if (await ConfirmContinueWithUnsavedChanges().ConfigureAwait(true))
            {
                _closeConfirmed = true;
                Close();
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            if (UnattendedMode) throw;
        }
        finally
        {
            _closePromptOpen = false;
        }
    }

    /// <summary>True when the design is current. A stale design is recomputed (after asking) before any export.</summary>
    private bool EnsureDesignCurrentForExport()
    {
        if (!_designStale) return true;
        if (!UnattendedMode)
        {
            TaskDialogButton recompute = new("Recompute");
            TaskDialogPage page = new()
            {
                Caption = "Export",
                Heading = "Inputs changed since the last Compute. Recompute and export?",
                Icon = TaskDialogIcon.Warning,
                Buttons = { recompute, TaskDialogButton.Cancel }
            };
            if (TaskDialog.ShowDialog(this, page) != recompute) return false;
        }
        Compute();
        return !_designStale && _design is not null;
    }

    /// <summary>Compute rebuilds the pattern, so manual hole edits and the undo history are lost. Ask first.</summary>
    private bool ConfirmRecomputeOverManualEdits()
    {
        if (_design is null) return true;
        int manual = _design.Pattern.Holes.Count(h => h.IsManual);
        if (manual == 0 && _undoStack.Count == 0) return true;
        int edits = manual > 0 ? manual : _undoStack.Count;
        return Ask("recompute-over-edits", $"Recompute discards {edits} manual hole edits. Continue?", "Recompute",
            MessageBoxButtons.YesNo, DialogResult.Yes) == DialogResult.Yes;
    }

    private static readonly System.Text.Json.JsonSerializerOptions FingerprintOptions = new()
    {
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    private static string InputFingerprint(DesignInput input) =>
        System.Text.Json.JsonSerializer.Serialize(input, FingerprintOptions);

    /// <summary>Marks the design stale when the input differs from <paramref name="before"/>, dirty otherwise.</summary>
    private void MarkInputChanged(string before, string status)
    {
        if (InputFingerprint(_input) != before)
        {
            MarkDesignStale(status);
            return;
        }
        MarkDirty();
        RefreshComputeState();
        _statusText.Text = status;
    }

    private ProjectDocument BuildProjectDocument()
    {
        DetonatorSeriesCatalog.Pin(_input); // DAT-6: the saved input carries the series times it uses
        List<BlastDesign> designs = [];
        if (_design is not null) designs.Add(_design);
        return new ProjectDocument
        {
            Project = new AppProject
            {
                ProjectName = _input.ProjectName,
                TunnelName = _input.TunnelName,
                Settings = _projectSettings,
                ModifiedAt = DateTime.Now
            },
            Input = _input,
            DesignIsStale = _designStale && _design is not null,
            Designs = designs,
            DesignSnapshots = _designSnapshots.ToList(),
            LearningFeatureSnapshots = _design is null ? [] : [CurrentLearningSnapshot()],
            FieldResults = _fieldResults.ToList(),
            ExplosiveProducts = ProjectSnapshotProducts(), // DAT-6: the rows this project uses; the library lives in the user library
            NepalRockUnits = MergeNepalRockUnits([.. _nepalRockUnits, ReadCurrentNepalRockUnit()]),
            CalibrationSuggestions = _calibrationSuggestions.ToList(),
            ConstructionEntities = _canvas.GetConstructionEntities()
        };
    }
}
