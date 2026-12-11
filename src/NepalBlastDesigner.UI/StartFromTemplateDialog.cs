using System.Text.Json;
using System.Text.Json.Serialization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

/// <summary>
/// The three-click "Start" dialog (V6 S8 §2): a shape row (click 1, reusing
/// <see cref="TunnelSectionWizardForm"/>'s iSURE layout) plus a template row (click 2 - the six
/// Nepal design-basis templates, the built-in generic templates, and any user-saved templates,
/// all in one list). OK confirms every readiness group at once so click 3 (Compute) is
/// immediately available. Power users can still open Geometry ▸ Define Tunnel Section or any
/// individual dialog afterwards to edit a confirmed group.
/// </summary>
internal sealed class StartFromTemplateDialog : Form
{
    private readonly Label _shapeSummary = new()
    {
        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0),
        Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
    };

    private readonly ListBox _list = new()
    {
        Dock = DockStyle.Left, Width = 320, Font = new Font("Segoe UI", 9f),
        BorderStyle = BorderStyle.None, IntegralHeight = false,
        // Template names/descriptions routinely exceed 320px (e.g. "HRT — Higher Himalaya
        // Gneiss (Class II, Boome...") and ListBox clips them with no ellipsis and no way to
        // read the rest - found via --screenshot-ui-audit. A horizontal scrollbar at least
        // lets the user read the full item instead of losing text silently.
        // UI-58: the list is now sized from the longest name (FitListWidth), so no horizontal scrollbar.
        HorizontalScrollbar = true, // UI-58: only appears when a name is wider than the list can grow
    };

    private readonly Label _description = new()
    {
        Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9f), ForeColor = Color.FromArgb(50, 70, 90),
        Padding = new Padding(12, 8, 8, 8), TextAlign = ContentAlignment.TopLeft,
    };

    private readonly Label _builtInBadge = new()
    {
        Dock = DockStyle.Top, Height = 20, Font = new Font("Segoe UI", 7.5f, FontStyle.Italic),
        ForeColor = Color.FromArgb(100, 120, 160), TextAlign = ContentAlignment.MiddleRight, Padding = new Padding(0, 0, 8, 0),
    };

    private readonly Label _problems = new()
    {
        Dock = DockStyle.Bottom, Height = 34, Visible = false, AutoEllipsis = true, ForeColor = Color.FromArgb(160, 60, 20),
        Font = new Font("Segoe UI", 8f), Padding = new Padding(8, 2, 8, 2),
    };

    private readonly Button _loadBtn = new() { Text = "OK", DialogResult = DialogResult.OK, Width = 96, Height = 28 };
    private readonly Button _cancelBtn = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 90, Height = 28 };
    private readonly Button _deleteBtn = new() { Text = "Delete", Width = 80, Height = 28, Enabled = false };
    private readonly Button _saveAsTemplateBtn = new() { Text = "Save current design as template…", Width = 210, Height = 28 };

    private List<DesignTemplate> _allTemplates = [];
    private DesignInput _shapeInput;
    private readonly DesignInput _currentDesign;

    public DesignInput? Result { get; private set; }

    public StartFromTemplateDialog(DesignInput currentDesign)
    {
        _currentDesign = currentDesign;
        _shapeInput = CloneInput(currentDesign);

        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Start Design";
        Size = new Size(760, 480);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9f);

        // ── Row 1: shape/size (click 1) ─────────────────────────────────────────────────
        Panel shapeRow = new() { Dock = DockStyle.Top, Height = 40, BackColor = Color.FromArgb(238, 242, 246) };
        Button editShape = new() { Text = "Edit shape…", Dock = DockStyle.Right, Width = 110 };
        editShape.Click += (_, _) => EditShape();
        shapeRow.Controls.Add(editShape);
        shapeRow.Controls.Add(_shapeSummary);

        // ── Row 2: template picker (click 2) ────────────────────────────────────────────
        Panel right = new() { Dock = DockStyle.Fill };
        right.Controls.Add(_description);
        right.Controls.Add(_builtInBadge);
        right.Controls.Add(_problems);
        Splitter splitter = new() { Dock = DockStyle.Left, Width = 5 };

        Panel btnBar = new() { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(8, 6, 8, 6), BackColor = Color.FromArgb(240, 242, 245) };
        FlowLayoutPanel btnFlow = new() { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        _deleteBtn.Margin = new Padding(0, 0, 20, 0);
        btnFlow.Controls.Add(_deleteBtn);
        btnFlow.Controls.Add(_cancelBtn);
        btnFlow.Controls.Add(_loadBtn);
        btnBar.Controls.Add(btnFlow);
        FlowLayoutPanel saveFlow = new() { Dock = DockStyle.Left, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        saveFlow.Controls.Add(_saveAsTemplateBtn);
        btnBar.Controls.Add(saveFlow);

        Controls.Add(right);
        Controls.Add(splitter);
        Controls.Add(_list);
        Controls.Add(btnBar);
        Controls.Add(shapeRow);

        AcceptButton = _loadBtn;
        CancelButton = _cancelBtn;

        _list.SelectedIndexChanged += OnSelectionChanged;
        _loadBtn.Click += (_, _) => CommitSelection();
        _deleteBtn.Click += OnDeleteClick;
        _list.DoubleClick += (_, _) => CommitSelection();
        _saveAsTemplateBtn.Click += (_, _) => SaveCurrentDesignAsTemplate();

        RefreshShapeSummary();
        LoadTemplates();
        Shown += (_, _) => FitListWidth(); // UI-58: needs the final DPI-scaled client size
        // UI-58: set last so the scaling pass runs once the window has its DPI
        AutoScaleDimensions = new SizeF(96F, 96F);
        DialogScreenFit.Attach(this);
    }

    private void EditShape()
    {
        using TunnelSectionWizardForm dialog = new(_shapeInput);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _shapeInput = dialog.Result;
        RefreshShapeSummary();
    }

    private void RefreshShapeSummary()
    {
        _shapeSummary.Text = $"Shape: {_shapeInput.GeometryType} — {_shapeInput.Width:0.##} x {_shapeInput.Height:0.##} m, advance {_shapeInput.Advance:0.##} m";
    }

    private void SaveCurrentDesignAsTemplate()
    {
        string suggested = string.IsNullOrWhiteSpace(_currentDesign.TunnelName)
            ? (_currentDesign.ProjectName.Length > 0 ? _currentDesign.ProjectName : "My design")
            : _currentDesign.TunnelName;

        using Form prompt = new()
        {
            Text = "Save as template", Size = new Size(400, 185), FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterParent, Font = new Font("Segoe UI", 9f),
        };
        prompt.Controls.Add(new Label { Text = "Template name:", Location = new Point(10, 12), Size = new Size(120, 18) });
        TextBox nameBox = new() { Location = new Point(10, 32), Size = new Size(365, 23), Text = suggested };
        prompt.Controls.Add(nameBox);
        prompt.Controls.Add(new Label { Text = "Description (optional):", Location = new Point(10, 62), Size = new Size(160, 18) });
        TextBox descBox = new() { Location = new Point(10, 82), Size = new Size(365, 23) };
        prompt.Controls.Add(descBox);
        Button saveBtn = new() { Text = "Save", DialogResult = DialogResult.OK, Location = new Point(210, 118), Size = new Size(80, 26) };
        Button cancelBtn = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(298, 118), Size = new Size(72, 26) };
        prompt.Controls.AddRange([saveBtn, cancelBtn]);
        prompt.AcceptButton = saveBtn;
        prompt.CancelButton = cancelBtn;
        prompt.AutoScaleMode = AutoScaleMode.Dpi;
        // UI-58: set last so the scaling pass runs once the window has its DPI
        prompt.AutoScaleDimensions = new SizeF(96F, 96F);

        if (prompt.ShowDialog(this) != DialogResult.OK) return;
        string name = nameBox.Text.Trim();
        if (name.Length == 0) return;

        try
        {
            DesignTemplates.SaveUserTemplate(name, descBox.Text.Trim(), _currentDesign);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CrashLog.Write(ex);
            MessageBox.Show(this, $"The template was not saved.\n\n{ex.Message}", "Save as template", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        LoadTemplates();
    }

    private void LoadTemplates()
    {
        List<DesignTemplate> nepalTemplates = [.. NepalDesignTemplateCatalog.Templates.Select(t =>
            new DesignTemplate(t.Name, t.Description + $"{Environment.NewLine}{Environment.NewLine}Source: {t.Citation}", t.Build(), IsBuiltIn: true))];
        _allTemplates = [.. nepalTemplates, .. DesignTemplates.BuiltIn, .. DesignTemplates.LoadUserTemplates(out List<string> problems)];
        _list.Items.Clear();
        foreach (DesignTemplate t in _allTemplates) _list.Items.Add(t.Name);
        if (_list.Items.Count > 0) _list.SelectedIndex = 0;
        _problems.Text = problems.Count == 0 ? "" : $"{problems.Count} template file(s) could not be read: {string.Join("; ", problems)}";
        _problems.Visible = problems.Count > 0;
        if (IsHandleCreated) FitListWidth();
    }

    // UI-58: DPI-aware list width = longest name (measured with the list font) + scrollbar + padding, at most 45 % of the dialog.
    private void FitListWidth()
    {
        int widest = 0;
        foreach (object item in _list.Items)
            widest = Math.Max(widest, TextRenderer.MeasureText(item.ToString() ?? "", _list.Font).Width);
        int wanted = widest + SystemInformation.VerticalScrollBarWidth + TextRenderer.MeasureText("MMM", _list.Font).Width;
        int max = (int)(ClientSize.Width * 0.55);
        int min = (int)(ClientSize.Width * 0.25);
        _list.Width = Math.Clamp(wanted, min, Math.Max(min, max));
    }

    private void OnSelectionChanged(object? s, EventArgs e)
    {
        int idx = _list.SelectedIndex;
        if (idx < 0 || idx >= _allTemplates.Count)
        {
            _description.Text = "";
            _builtInBadge.Text = "";
            _loadBtn.Enabled = false;
            _deleteBtn.Enabled = false;
            return;
        }

        DesignTemplate t = _allTemplates[idx];
        _description.Text = t.Description;
        _builtInBadge.Text = t.IsBuiltIn ? "Built-in template" : "User template";
        _loadBtn.Enabled = true;
        _deleteBtn.Enabled = !t.IsBuiltIn;
    }

    private void CommitSelection()
    {
        int idx = _list.SelectedIndex;
        if (idx < 0 || idx >= _allTemplates.Count) return;
        DesignTemplate template = _allTemplates[idx];

        // Template supplies geology/drilling/explosive/firing; the shape row (click 1) always
        // wins for geometry/advance - a template's own dimensions are a suggestion only, never
        // an override, per V6 S8 §3.
        DesignInput merged = CloneInput(template.Input);
        merged.GeometryType = _shapeInput.GeometryType;
        merged.Width = _shapeInput.Width;
        merged.Height = _shapeInput.Height;
        merged.ArchRadius = _shapeInput.ArchRadius;
        merged.SidewallHeight = _shapeInput.SidewallHeight;
        merged.InvertDish = _shapeInput.InvertDish;
        merged.SidewallRadius = _shapeInput.SidewallRadius;
        merged.FlatInvert = _shapeInput.FlatInvert;
        merged.Advance = _shapeInput.Advance;
        merged.ContourQualityTargetSetting = _shapeInput.ContourQualityTargetSetting;
        merged.SectionDefinitionConfirmed = true;
        // Selecting a template + OK confirms every readiness group at once (V6 S8 §2).
        merged.RockMassQualityConfirmed = true;
        merged.DrillingDetailsConfirmed = true;
        merged.ExplosiveDetailsConfirmed = true;
        merged.FiringDetailsConfirmed = true;

        Result = merged;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void OnDeleteClick(object? s, EventArgs e)
    {
        int idx = _list.SelectedIndex;
        if (idx < 0 || idx >= _allTemplates.Count) return;
        DesignTemplate t = _allTemplates[idx];
        if (t.IsBuiltIn) return;

        if (MessageBox.Show(this, $"Delete user template \"{t.Name}\"?", "Delete template",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        // The file itself is known. Searching the files for the name deleted the first one that contained it.
        try
        {
            if (t.FilePath is not null) File.Delete(t.FilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CrashLog.Write(ex);
            MessageBox.Show(this, $"The template was not deleted.\n\n{ex.Message}", "Delete template", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        LoadTemplates();
    }

    private static DesignInput CloneInput(DesignInput source) =>
        source.Clone();
}
