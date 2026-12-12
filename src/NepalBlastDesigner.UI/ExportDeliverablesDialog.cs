using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

/// <summary>The exports the application really has. Each one calls the same writer the old button called.</summary>
internal enum ExportDeliverableId { RoundSheetPdf, Dxf, CsvSet, ReportSet, Print }

/// <summary>EXP-14: everything the dialog needs from the main window, so the dialog holds no reference to it.</summary>
internal sealed class ExportDeliverablesContext
{
    public BlastDesign? Design { get; init; }
    public bool DesignStale { get; init; }
    public ProjectSettings Settings { get; init; } = new();
    /// <summary>The existing default file name: (what, extension) to "Project_Tunnel_CH_what.ext".</summary>
    public Func<string, string, string> FileName { get; init; } = (what, ext) => what + ext;
    /// <summary>Writers take the full path of the deliverable's main file and return every file written.</summary>
    public Dictionary<ExportDeliverableId, Func<string, IReadOnlyList<string>>> Writers { get; init; } = [];
    /// <summary>Sends the Round Sheet to a printer. Returns what happened, in words.</summary>
    public Func<string>? Print { get; init; }
    public ExportDeliverableId? PreTick { get; init; }
}

internal sealed class ExportDeliverablesDialog : Form
{
    // The file set of ReportSetExporter.WriteCsvSet: base + suffix + ".csv". Shown as a preview only; the result list
    // below the grid always shows the files that were really written.
    private static readonly string[] CsvSetSuffixes =
    [
        "", "_delay_review", "_learning_features", "_learning_quality", "_construction_geometry",
        "_field_results", "_explosive_library", "_nepal_rock_units", "_calibration_suggestions"
    ];

    private sealed record Deliverable(ExportDeliverableId Id, string Title, string Format, string Options, string[] Files, bool WritesFiles = true)
    {
        public string MainFile => Files.Length > 0 ? Files[0] : "";
    }

    private readonly ExportDeliverablesContext _ctx;
    private readonly List<Deliverable> _items;
    private readonly DataGridView _grid = new() { AllowUserToResizeRows = false };
    private readonly DataGridView _preflight = new() { AllowUserToResizeRows = false };
    private readonly DataGridView _result = new() { AllowUserToResizeRows = false };
    private readonly TextBox _folder = new() { Dock = DockStyle.Fill };
    private readonly Button _browse = new() { Text = "Browse...", AutoSize = true, MinimumSize = new Size(80, 26) };
    private readonly Button _export = new() { Text = "Export", AutoSize = true, MinimumSize = new Size(130, 28) };
    private readonly Button _close = new() { Text = "Close", AutoSize = true, MinimumSize = new Size(80, 28), DialogResult = DialogResult.Cancel };
    private readonly Button _openFolder = new() { Text = "Open folder", AutoSize = true, MinimumSize = new Size(100, 28), Enabled = false };
    private readonly CheckBox _draftOk = new() { AutoSize = true, Visible = false, Text = "Export anyway: every file carries the DRAFT stamp" };
    private readonly Label _summary = new() { Dock = DockStyle.Fill, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, Text = "Nothing exported yet." };
    private readonly ToolTip _tips = new() { ShowAlways = true, AutoPopDelay = 20000 };
    private bool _loading = true;

    /// <summary>Every file written since the dialog opened.</summary>
    public List<string> WrittenFiles { get; } = [];

    public ExportDeliverablesDialog(ExportDeliverablesContext context)
    {
        _ctx = context;
        _items = BuildItems(context);
        Text = "Export Deliverables";
        ClientSize = new Size(1180, 720); // wide enough for the full file name preview
        MinimumSize = new Size(760, 640);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        CancelButton = _close;

        BuildLayout();
        FillGrid();
        string last = UserPreferences.LastExportFolder;
        _folder.Text = last.Length > 0 && Directory.Exists(last) ? last : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        _loading = false;
        Refresh_();

        EngineeringDialogStyle.Apply(this, "Export deliverables",
            "Choose what to issue. File names follow the project naming; the pre-flight checks run before anything is written.", _export, withChecks: true);
        Refresh_();
    }

    private static List<Deliverable> BuildItems(ExportDeliverablesContext c)
    {
        string sheet = c.FileName("round_sheet", ".pdf");
        string dxf = c.FileName("blast_pattern", ".dxf");
        string csvBase = c.FileName("blast_design", "");
        string repBase = c.FileName("blast_report", "");
        string[] csv = [.. CsvSetSuffixes.Select(s => csvBase + s + ".csv")];
        string[] report =
        [
            repBase + ".html", repBase + ".pdf", repBase + ".dxf",
            .. CsvSetSuffixes.Select(s => repBase + s + ".csv"),
            repBase + "_decision_support.json", repBase + "_manifest.txt"
        ];
        return
        [
            new(ExportDeliverableId.RoundSheetPdf, "Round sheet", "PDF", "Face, tables and title block", [sheet]),
            new(ExportDeliverableId.Dxf, "Round drawing", "DXF", "Pattern with construction geometry", [dxf]),
            new(ExportDeliverableId.CsvSet, "CSV tables", "CSV x" + csv.Length, "Holes, delays, learning, geometry, libraries", csv),
            new(ExportDeliverableId.ReportSet, "Report set", "HTML, PDF, DXF, CSV, JSON", "Report with method trace, decision-support JSON, manifest", report),
            new(ExportDeliverableId.Print, "Print the round sheet", "Printer", "One landscape page, A3 when the printer has it", [], WritesFiles: false)
        ];
    }

    private void BuildLayout()
    {
        TableLayoutPanel root = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(0) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));           // 0 section label
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 168));      // 1 deliverables
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));           // 2 folder
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));           // 3 pre-flight label
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));        // 4 pre-flight
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));           // 5 result label
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 45));        // 6 result
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));           // 7 buttons
        Controls.Add(root);

        root.Controls.Add(SectionLabel("DELIVERABLES"), 0, 0);

        EngineeringGrid.Apply(_grid, readOnly: false);
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Include", HeaderText = "Include", FillWeight = 7 });
        AddTextColumn(_grid, "Deliverable", "Deliverable", 16);
        AddTextColumn(_grid, "Format", "Format", 15);
        AddTextColumn(_grid, "Options", "Options", 24);
        AddTextColumn(_grid, "FileName", "File name preview", 38);
        _grid.Columns["FileName"]!.MinimumWidth = 200;
        // Short columns take the width of their longest entry (no "Round s..." / "HTML, PDF, D..."); Options and the
        // file name share the rest.
        foreach (string name in new[] { "Include", "Deliverable", "Format" })
            _grid.Columns[name]!.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
        _grid.Columns["Options"]!.FillWeight = 38;
        _grid.Columns["FileName"]!.FillWeight = 62;
        EngineeringDialogStyle.FitGridHeaders(_grid);
        _grid.CurrentCellDirtyStateChanged += (_, _) => { if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        _grid.CellValueChanged += (_, e) => { if (!_loading && e.ColumnIndex == 0) Refresh_(); };
        _grid.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 1) return;
            if (e.ColumnIndex == 4)
                e.ToolTipText = _items[e.RowIndex].Files.Length == 0 ? "" : string.Join(Environment.NewLine, _items[e.RowIndex].Files.Select(f => Folder.Length > 0 ? Path.Combine(Folder, f) : f));
            else e.ToolTipText = Convert.ToString(_grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value) ?? "";
        };
        root.Controls.Add(_grid, 0, 1);

        TableLayoutPanel folder = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 8, 0, 4) };
        folder.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folder.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        folder.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folder.Controls.Add(new Label { Text = "Output folder", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 8, 0), UseMnemonic = false }, 0, 0);
        _folder.Margin = new Padding(0, 3, 6, 3);
        folder.Controls.Add(_folder, 1, 0);
        folder.Controls.Add(_browse, 2, 0);
        root.Controls.Add(folder, 0, 2);
        _folder.TextChanged += (_, _) => { if (!_loading) Refresh_(); };
        _browse.Click += (_, _) => BrowseFolder();

        root.Controls.Add(SectionLabel("PRE-FLIGHT"), 0, 3);
        EngineeringGrid.Apply(_preflight);
        AddTextColumn(_preflight, "Check", "Pre-flight check", 34);
        AddTextColumn(_preflight, "Result", "Result", 66);
        root.Controls.Add(_preflight, 0, 4);

        root.Controls.Add(SectionLabel("RESULT"), 0, 5);
        TableLayoutPanel resultHost = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        resultHost.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        resultHost.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        resultHost.Controls.Add(_summary, 0, 0);
        EngineeringGrid.Apply(_result);
        AddTextColumn(_result, "Deliverable", "Deliverable", 24);
        AddTextColumn(_result, "File", "File", 46);
        AddTextColumn(_result, "Outcome", "Outcome", 30);
        resultHost.Controls.Add(_result, 0, 1);
        root.Controls.Add(resultHost, 0, 6);

        // UI-69: the buttons are a footer docked to the form (was row 7 of root), so the dialog shell puts the Checks pane
        // above them, as in the other dialogs and the mockup.
        FlowLayoutPanel buttons = new() { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
        buttons.Controls.Add(_export);
        buttons.Controls.Add(_close);
        buttons.Controls.Add(_openFolder);
        _draftOk.Margin = new Padding(0, 6, 12, 0);
        buttons.Controls.Add(_draftOk);
        root.RowStyles[7].SizeType = SizeType.Absolute;
        root.RowStyles[7].Height = 0;
        Controls.Add(buttons);

        _draftOk.CheckedChanged += (_, _) => Refresh_();
        _export.Click += (_, _) => RunExport();
        _openFolder.Click += (_, _) => ExportService.OpenFolder(_folder.Text);
    }

    private static Label SectionLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
        ForeColor = UiPalette.MutedText,
        Margin = new Padding(0, 6, 0, 3),
        UseMnemonic = false
    };

    private static void AddTextColumn(DataGridView grid, string name, string header, float weight) =>
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = header, FillWeight = weight, ReadOnly = true });

    private void FillGrid()
    {
        HashSet<string> remembered = [.. UserPreferences.LastExportTicks.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        foreach (Deliverable item in _items)
        {
            bool ticked = item.Id == _ctx.PreTick || (item.WritesFiles && remembered.Contains(item.Id.ToString()));
            int row = _grid.Rows.Add(ticked, item.Title, item.Format, item.Options, FileCell(item));
            _grid.Rows[row].Cells["Deliverable"].Style.ForeColor = UiPalette.Text;
        }
    }

    private static string FileCell(Deliverable item) => item.Files.Length switch
    {
        0 => "(no file)",
        1 => item.Files[0],
        _ => $"{item.Files[0]} (+{item.Files.Length - 1} more)"
    };

    private IEnumerable<Deliverable> Ticked() =>
        _items.Where((_, i) => _grid.Rows[i].Cells["Include"].Value is true);

    private string Folder => _folder.Text.Trim();

    private void BrowseFolder()
    {
        using FolderBrowserDialog dialog = new() { Description = "Choose the output folder", UseDescriptionForTitle = true, SelectedPath = Directory.Exists(Folder) ? Folder : "" };
        if (dialog.ShowDialog(this) == DialogResult.OK) _folder.Text = dialog.SelectedPath;
    }

    private enum Level { Ok, Warn, Fail, Info }

    /// <summary>Re-runs the pre-flight checks and sets the state of the Export button.</summary>
    private void Refresh_()
    {
        if (_loading) return;
        List<(string Check, Level Level, string Text)> checks = [];
        bool blocked = false;
        BlastDesign? design = _ctx.Design;

        if (design is null) { checks.Add(("Design computed and current", Level.Fail, "Not computed. Compute a design first.")); blocked = true; }
        else if (_ctx.DesignStale) { checks.Add(("Design computed and current", Level.Fail, "Inputs changed after the last Compute. Compute again.")); blocked = true; }
        else checks.Add(("Design computed and current", Level.Ok, "Computed, no input edits since"));

        bool approvalRequired = _ctx.Settings.RequireEngineerApprovalForExports;
        bool needsDraftAck = false;
        if (design is not null)
        {
            bool approved = DesignApproval.IsApproved(design);
            string status = DesignApproval.StatusText(design);
            if (approved) checks.Add(("Engineer approval", Level.Ok, status));
            else if (approvalRequired)
            {
                checks.Add(("Engineer approval", Level.Fail, $"Required by project settings, missing. {status}"));
                needsDraftAck = true;
            }
            else checks.Add(("Engineer approval", Level.Warn, $"Not required by project settings. {status}"));

            string stamp = DesignApproval.Stamp(design);
            checks.Add(("Stamp on every output", stamp.Length == 0 ? Level.Ok : Level.Warn, stamp.Length == 0 ? "None" : stamp));

            int errors = design.Warnings.Count(w => w.Severity == WarningSeverity.Error);
            int warnings = design.Warnings.Count(w => w.Severity == WarningSeverity.Warning);
            checks.Add(("Open warnings", errors > 0 ? Level.Fail : warnings > 0 ? Level.Warn : Level.Ok,
                $"{Plural(errors, "error")}, {Plural(warnings, "warning")}, {design.Warnings.Count - errors - warnings} info"));

            string[] missing = MissingTitleBlockFields(design.Input);
            checks.Add(("Title block fields", missing.Length == 0 ? Level.Ok : Level.Warn,
                missing.Length == 0 ? "Project, tunnel, chainage, drawing no., revision, prepared and checked by are filled" : "Empty or still template text: " + string.Join(", ", missing)));
        }
        _draftOk.Visible = needsDraftAck;
        if (needsDraftAck && !_draftOk.Checked) blocked = true;

        List<Deliverable> ticked = [.. Ticked()];
        if (ticked.Any(t => t.Id == ExportDeliverableId.ReportSet) && !_ctx.Settings.IncludeDecisionSupportJson)
            checks.Add(("Decision-support JSON", Level.Warn, "Project setting is off, but the report set always writes it"));

        string folder = Folder;
        bool folderOk = folder.Length > 0 && folder.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Path.IsPathRooted(folder);
        if (!folderOk) { checks.Add(("Output folder", Level.Fail, "Enter a full folder path")); blocked = true; }
        else if (!Directory.Exists(folder)) checks.Add(("Output folder", Level.Info, "Does not exist yet; it will be created"));
        else checks.Add(("Output folder", Level.Ok, "Exists"));

        List<string> planned = [.. ticked.SelectMany(t => t.Files)];
        int overwrites = folderOk ? planned.Count(f => File.Exists(Path.Combine(folder, f))) : 0;
        checks.Add(("Files that would be overwritten", overwrites > 0 ? Level.Warn : Level.Ok,
            overwrites > 0 ? $"{overwrites} of {planned.Count} already {(overwrites == 1 ? "exists" : "exist")}" : "None"));

        if (planned.Count != planned.Distinct(StringComparer.OrdinalIgnoreCase).Count())
        { checks.Add(("File names", Level.Fail, "Two deliverables would write the same file")); blocked = true; }

        ShowChecks(checks);
        ShowDesignChecks(design, blocked);

        int n = planned.Count;
        bool printOnly = n == 0 && ticked.Any(t => t.Id == ExportDeliverableId.Print);
        _export.Text = printOnly ? "Print round sheet" : $"Export {n} file{(n == 1 ? "" : "s")}";
        _export.Enabled = !blocked && (n > 0 || printOnly);
    }

    private static string Plural(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    private static string[] MissingTitleBlockFields(DesignInput input)
    {
        DesignInput template = new();
        List<string> missing = [];
        void Check(string name, string value, string? templateValue = null)
        {
            if (string.IsNullOrWhiteSpace(value) || (templateValue is not null && value.Trim() == templateValue)) missing.Add(name);
        }
        Check("project", input.ProjectName, template.ProjectName);
        Check("tunnel", input.TunnelName);
        Check("chainage", input.Chainage);
        Check("drawing no.", input.DrawingNo);
        Check("revision", input.Revision);
        Check("prepared by", input.PreparedBy, template.PreparedBy);
        Check("checked by", input.CheckedBy, template.CheckedBy);
        return [.. missing];
    }

    private void ShowChecks(List<(string Check, Level Level, string Text)> checks)
    {
        _preflight.Rows.Clear();
        foreach ((string check, Level level, string text) in checks)
        {
            (string glyph, Color color) = level switch
            {
                Level.Ok => ("✓", UiPalette.Ok),
                Level.Warn => ("▲", UiPalette.Stale),
                Level.Fail => ("✕", Color.FromArgb(179, 38, 30)),
                _ => ("i", UiPalette.MutedText)
            };
            int row = _preflight.Rows.Add(check, glyph + "  " + text);
            _preflight.Rows[row].Cells["Result"].Style.ForeColor = color;
        }
    }

    /// <summary>UI-69: the Checks pane names what goes onto the sheets with the design: the stamp and each warning by its
    /// code, as in the mockup. The pre-flight grid above stays the gate; this list is what a reader of the sheet will see.</summary>
    private void ShowDesignChecks(BlastDesign? design, bool blocked)
    {
        List<DialogCheck> lines = [];
        if (design is null) lines.Add(new(DialogCheckLevel.Error, null, "No design yet. Compute a design first."));
        else
        {
            if (_ctx.DesignStale) lines.Add(new(DialogCheckLevel.Error, null, "Inputs changed after the last Compute. Exports are blocked until you compute again."));
            string stamp = DesignApproval.Stamp(design);
            if (stamp.Length > 0) lines.Add(new(DialogCheckLevel.Warning, null, $"Every sheet carries the {stamp} stamp. Approve in Output > Approval."));
            foreach (DesignWarning w in design.Warnings.Where(w => w.Severity != WarningSeverity.Info)
                         .OrderBy(w => w.Severity == WarningSeverity.Error ? 0 : 1).Take(6))
                lines.Add(new(w.Severity == WarningSeverity.Error ? DialogCheckLevel.Error : DialogCheckLevel.Warning, w.Code, w.Message));
            int more = design.Warnings.Count(w => w.Severity != WarningSeverity.Info) - 6;
            if (more > 0) lines.Add(new(DialogCheckLevel.Info, null, $"{more} more in the Warnings panel."));
        }
        if (!blocked && lines.Count == 0) lines.Add(new(DialogCheckLevel.Ok, null, "Ready to export."));
        EngineeringDialogStyle.SetChecks(this, lines);
    }

    private void RunExport()
    {
        List<Deliverable> ticked = [.. Ticked()];
        string folder = Folder;
        List<string> planned = [.. ticked.SelectMany(t => t.Files)];
        int overwrites = planned.Count(f => File.Exists(Path.Combine(folder, f)));
        if (overwrites > 0 && !MainForm.UnattendedMode)
        {
            DialogResult answer = MessageBox.Show(this, $"{Plural(overwrites, "file")} in this folder will be replaced. Continue?", "Export",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;
        }

        UseWaitCursor = true;
        _export.Enabled = false;
        _result.Rows.Clear();
        int written = 0, errors = 0;
        try
        {
            Directory.CreateDirectory(folder);
            foreach (Deliverable item in ticked.Where(t => t.WritesFiles))
            {
                try
                {
                    IReadOnlyList<string> files = _ctx.Writers[item.Id](Path.Combine(folder, item.MainFile));
                    foreach (string file in files)
                    {
                        _result.Rows.Add(item.Title, Path.GetFileName(file), "✓  written");
                        WrittenFiles.Add(file);
                        written++;
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    CrashLog.Write(ex);
                    errors++;
                    int row = _result.Rows.Add(item.Title, item.MainFile, "✕  " + ex.Message);
                    _result.Rows[row].Cells["Outcome"].Style.ForeColor = Color.FromArgb(179, 38, 30);
                }
            }
            if (ticked.Any(t => t.Id == ExportDeliverableId.Print) && _ctx.Print is not null)
            {
                try { _result.Rows.Add("Print the round sheet", "(printer)", _ctx.Print()); }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    CrashLog.Write(ex);
                    errors++;
                    int row = _result.Rows.Add("Print the round sheet", "(printer)", "✕  " + ex.Message);
                    _result.Rows[row].Cells["Outcome"].Style.ForeColor = Color.FromArgb(179, 38, 30);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            CrashLog.Write(ex);
            errors++;
            int row = _result.Rows.Add("Output folder", folder, "✕  " + ex.Message);
            _result.Rows[row].Cells["Outcome"].Style.ForeColor = Color.FromArgb(179, 38, 30);
        }
        finally
        {
            UseWaitCursor = false;
        }

        _summary.Text = errors == 0 ? $"{Plural(written, "file")} written to {folder}." : $"{Plural(written, "file")} written, {Plural(errors, "error")}. See the list below.";
        _summary.ForeColor = errors == 0 ? UiPalette.Ok : Color.FromArgb(179, 38, 30);
        _openFolder.Enabled = Directory.Exists(folder);
        if (written > 0)
        {
            UserPreferences.LastExportFolder = folder;
            UserPreferences.LastExportTicks = string.Join(",", ticked.Where(t => t.WritesFiles).Select(t => t.Id));
        }
        Refresh_();
    }
}
