using System.Drawing.Drawing2D;
using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Engine.Geometry;
using NepalBlastDesigner.Export;
using NepalBlastDesigner.Intelligence;

namespace NepalBlastDesigner.UI;

public sealed partial class MainForm : Form
{
    private readonly BlastCanvasControl _canvas = new();
    private readonly DataGridView _schedule = new();
    private readonly DataGridView _blastParameterGrid = new();
    private Font? _blastParameterTotalRowFont;
    private readonly DataGridView _chargingGrid = new();
    private readonly DataGridView _zoneOutputGrid = new();
    private readonly DataGridView _methodComparisonGrid = new();
    private readonly DataGridView _delayGrid = new();
    private readonly DataGridView _constructionGrid = new();
    private readonly ListBox _summary = new();
    private readonly DataGridView _warnings = new();
    private readonly ListBox _intelligence = new();
    private readonly ListBox _estimate = new();
    private readonly DataGridView _calibrationGrid = new();
    private readonly DataGridView _learningQualityGrid = new();
    private readonly LearningDashboardControl _learningDashboard = new();
    private readonly ComputeCoordinator _computeCoordinator = new();
    private readonly DesignBasisPanel _designBasis = new();
    private readonly RibbonShellControl _ribbon = new();
    private readonly OutputPageControl _outputPage = new();
    private readonly PhaseStripControl _phaseStrip = new();
    private readonly PhasePropertiesPanel _phaseProperties = new();
    private readonly TreeView _modelTree = new();
    private readonly WebBrowser _reportPreview = new();
    private FlowLayoutPanel? _canvasOverlay;
    private bool _cartridgeCountChosen;
    private SplitContainer? _mainSplit;
    private SplitContainer? _centerSplit;
    private Action? _applyCenterSplit;
    private readonly ToolStripButton _ribbonPanelToggle = new("Ribbon");
    private readonly ToolStripButton _tablesPanelToggle = new("Tables");
    private readonly ToolStripButton _basisPanelToggle = new("Design Basis");
    // UI-60: model tree (left dock), status-bar readouts and the zone filter of the Drillhole Schedule.
    private readonly ToolStripButton _modelTreeToggle = new("Model Tree");
    private readonly ModelTreePanel _modelTreePanel = new();
    private SplitContainer? _treeSplit;
    private HoleGroupType? _zoneFilter;
    private readonly ToolStripStatusLabel _cursorStatus = new("X -   Y -") { AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _selectionStatus = new("Selection: none");
    private readonly ToolStripStatusLabel _checksStatus = new("Checks: -") { IsLink = false, ToolTipText = "Open the Warnings table" };
    private readonly ToolStripStatusLabel _methodStatus = new("");
    private readonly ToolStripStatusLabel _stateStatus = new("Draft");
    private readonly List<(ToolStripItem Item, ToolStripSeparator? Separator)> _statusSegments = [];
    private readonly ListBox _fieldResultList = new();
    private readonly ComboBox _explosiveLibrary = new();
    private readonly ListBox _nepalRockList = new();
    private readonly TabControl _leftTabs = new();
    private readonly TabControl _bottomTabs = new();
    private readonly ToolStripButton _computeButton = new("Compute");
    private readonly ToolStripButton _exportButton = new("Export Samples");
    private readonly ToolStripButton _saveButton = new("Save");
    private readonly ToolStripButton _openButton = new("Open");
    private readonly ToolStripButton _newButton = new("New");
    private readonly ToolStripButton _demoDefaultsButton = new("Demo Defaults");
    private readonly ToolStripButton _reportButton = new("Export Report");
    private readonly ToolStripButton _workflowButton = new("Design Workflow");
    private readonly ToolStripButton _sectionWizardButton = new("Cross Section Designer");
    private readonly ToolStripButton _measureButton = new("Measure");
    private readonly ToolStripButton _lineToolButton = new("Line");
    private readonly ToolStripButton _curveToolButton = new("Curve");
    private readonly ToolStripButton _circleToolButton = new("Circle");
    private readonly ToolStripButton _clearDraftButton = new("Clear Draw");
    private readonly ToolStripButton _addHoleButton = new("Add Hole");
    private readonly ToolStripButton _editHoleButton = new("Edit Hole");
    private readonly ToolStripButton _deleteHoleButton = new("Delete Hole");
    private readonly ToolStripButton _undoButton = new("Undo");
    private readonly ToolStripButton _redoButton = new("Redo");
    private readonly ToolStripButton _patternViewButton = new("Pattern");
    private readonly ToolStripButton _delayViewButton = new("Delay");
    private readonly ToolStripButton _chargingViewButton = new("Charge");
    private readonly ToolStripButton _gridToggleButton = new("Grid");
    private readonly ToolStripButton _labelsToggleButton = new("Labels");
    private readonly ToolStripButton _bottomsToggleButton = new("Bottoms");
    private readonly ToolStripButton _delayLabelsToggleButton = new("Delay#");
    private readonly ToolStripButton _zoneLinesToggleButton = new("Rings");
    private readonly ToolStripMenuItem _showGridMenuItem = new("Show Grid") { CheckOnClick = true };
    private readonly ToolStripMenuItem _showHoleLabelsMenuItem = new("Show Hole Labels") { CheckOnClick = true };
    private readonly ToolStripMenuItem _showHoleBottomsMenuItem = new("Show Hole Bottoms / Toe Positions") { CheckOnClick = true };
    private readonly ToolStripMenuItem _showDetonatorLabelsMenuItem = new("Show Detonator Labels") { CheckOnClick = true, Checked = true };
    private readonly ToolStripMenuItem _showZoneLinesMenuItem = new("Show Zone / Ring Connection Lines") { CheckOnClick = true, Checked = true };
    private readonly ToolStripStatusLabel _statusText = new("Ready");
    private readonly Label _holeCountStrip = new();
    private readonly ToolTip _toolTip = new();
    private readonly System.Windows.Forms.Timer _autosaveTimer = new() { Interval = 5 * 60 * 1000 };
    // Blastability radio buttons — stored so ApplyInputToFields can sync them on load
    private RadioButton[] _blastRbs = [];
    private readonly CheckBox _chkInfoIds          = new() { Text = "Hole IDs",        AutoSize = true, Checked = true };
    private readonly CheckBox _chkInfoDelayNums    = new() { Text = "Delay labels",    AutoSize = true, Checked = true };
    private readonly CheckBox _chkInfoGrid         = new() { Text = "Grid",            AutoSize = true, Checked = false };
    private readonly CheckBox _chkInfoZoneLines    = new() { Text = "Zone lines",      AutoSize = true, Checked = true };
    private readonly CheckBox _chkInfoChargeColour = new() { Text = "Charge colours",  AutoSize = true, Checked = false };
    private readonly CheckBox _chkInfoLookout      = new() { Text = "Lookout lines",   AutoSize = true, Checked = false };
    private readonly Dictionary<string, Control> _fields = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ToolStripButton> _workflowLabels = [];
    private readonly List<FieldResult> _fieldResults = [];
    private readonly List<CalibrationSuggestion> _calibrationSuggestions = [];
    private readonly List<ExplosiveProduct> _explosiveProducts = StartupProducts();
    private readonly List<NepalRockUnit> _nepalRockUnits = StartupRockUnits();
    private ProjectSettings _projectSettings = new();
    private DesignInput _input = new();
    private BlastDesign? _design;
    private BlastHole? _selectedHole;
    private DesignPhase _activePhase = DesignPhase.Profile;
    private string? _projectPath;
    private readonly Stack<List<HoleState>> _undoStack = new();
    private readonly Stack<List<HoleState>> _redoStack = new();
    private List<HoleState>? _pendingScheduleUndo;
    private List<HoleState>? _pendingCanvasDragUndo;
    private HolesOnLineDialog? _pendingHoleLine;
    private bool _isDirty;
    private bool _designStale;
    // DAT-1: design-snapshot history loaded from the project file; carried through every save.
    private List<DesignSnapshotRecord> _designSnapshots = [];
    private bool _autosaveInProgress;
    private bool _suppressDirty;
    private TabPage? _warningsTab;
    private int _warningCount;
    private DateTime? _lastAutosaveAt;

    public MainForm()
    {
        // Per-monitor v2 DPI awareness (see csproj ApplicationHighDpiMode) only scales pixel
        // constants automatically when the top-level form opts in; without this the fixed
        // Height/Width values throughout the shell (ribbon, bottom panel, canvas overlay) stay
        // at their 96-DPI pixel values while Windows GDI-stretches the rendered bitmap, clipping
        // text descenders and buttons at 125%+ scaling.
        AutoScaleMode = AutoScaleMode.Dpi;
        _phaseProperties.ApplyInputEdit = ApplyPhasePanelEdit;
        _phaseProperties.ApplySimulationDetail = detail =>
        {
            if (_input.SimulationDetail == detail) return;
            _input.SimulationDetail = detail;
            if (_design is not null) _design.Input.SimulationDetail = detail;
            _outputPage.SetSimulationDetail(detail);
            MarkDirty();
            _statusText.Text = $"Simulation detail set to {detail}. The blast design is unchanged.";
        };
        _phaseProperties.ApplySimulationOption = (edit, message) =>
        {
            edit(_input);
            if (_design is not null) edit(_design.Input);
            _outputPage.EditSimulationOptions(edit);
            MarkDirty();
            _statusText.Text = message + " The blast design is unchanged.";
        };
        _phaseProperties.OpenDetailDialog = key =>
        {
            switch (key)
            {
                case "section": OpenTunnelSectionWizard(); break;
                case "rock": OpenRockMassQuality(); break;
                case "drilling": OpenDrillingEquipmentDialog(); break;
                case "explosive": OpenExplosiveProductDialog(); break;
                case "timing": OpenDetonatorDelayDialog(); break;
            }
        };
        Text = Branding.ProductName;
        Icon = AboutDialog.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        // UI-60: 1440x900 logical (device pixels at the monitor's scale; a raw 1500x900 opened at about 1000x600
        // logical on a 150 % screen and clipped the panels). Clamp to the working area and start maximized whenever
        // the window would fill most of it (small or scaled screens), so nothing renders under the taskbar.
        Rectangle workingArea = Screen.FromPoint(MousePosition).WorkingArea;
        Size wanted = LogicalToDeviceUnits(new Size(1440, 900));
        Width = Math.Min(wanted.Width, workingArea.Width);
        Height = Math.Min(wanted.Height, workingArea.Height);
        if (Width >= workingArea.Width * 9 / 10 || Height >= workingArea.Height * 9 / 10)
        {
            WindowState = FormWindowState.Maximized;
        }
        MinimumSize = LogicalToDeviceUnits(new Size(760, 480)); // below this the ribbon and step bar cannot fit at all
        KeyPreview = true; // lets ProcessCmdKey catch Esc before controls eat it
        _canvas.SheetFurnitureEnabled = false;
        _canvas.SectionViewChanged += (_, _) => OnSectionViewChanged();
        _canvas.HoleSelected += (_, hole) => SelectHole(hole);
        _canvas.HoleEditRequested += (_, hole) => { SelectHole(hole); EditSelectedHole(); };
        _canvas.HoleLineCompleted += (_, pts) => PlaceHolesOnLine(pts.P1, pts.P2);
        _canvas.HoleDragStarted += (_, _) => _pendingCanvasDragUndo = CaptureHoleStates();
        _canvas.HoleDragCompleted += (_, hole) =>
        {
            if (_pendingCanvasDragUndo is not null && _design is not null)
            {
                CommitUndo(_pendingCanvasDragUndo);
                _pendingCanvasDragUndo = null;
            }
            if (_design is not null)
            {
                hole.IsManual = true;
                UpdateRealCoordinates(hole, _design.Input);
                FillSchedule(_design);
                RefreshDerivedViews();
                MarkDirty();
                _statusText.Text = $"Moved {hole.HoleId} to ({hole.X:F3}, {hole.Y:F3}) m";
            }
        };
        _canvas.CoordinateChanged += (_, e) => UpdateCanvasCoordinateStatus(e);
        _canvas.ConstructionChanged += (_, _) =>
        {
            FillConstructionSchedule();
            if (_design is not null) UpdateReportPreview(_design);
            UpdateModelTree();
            MarkDirty();
        };
        _canvas.MouseClick += OnCanvasRightClick;
        WireDesignBasisPanel();
        BuildShell();
        _input = CreateNewProjectInput();
        ApplyInputToFields(_input);
        _canvas.LoadSection(_input, zoomToFit: true);
        BuildStartCard();
        SetCanvasView(CanvasViewMode.Pattern);
        _autosaveTimer.Tick += async (_, _) => await AutosaveAsync().ConfigureAwait(true);
        _autosaveTimer.Start();
        RefreshComputeState();
    }

    private void BuildShell()
    {
        TableLayoutPanel shell = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        // Without a column style the single column is AutoSize and grows to its widest child's preferred width (the
        // status strip with all readouts, about 1150 logical px). A smaller window then clipped Design Basis, the last
        // step and the status bar on the right instead of reflowing. Percent keeps the column at the window width.
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, RibbonShellControl.PreferredRibbonHeight));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        Controls.Add(shell);

        _ribbon.CommandInvoked += OnRibbonCommand;
        _ribbon.PhaseRequested += (_, phase) => SelectPhase(phase);
        _ribbon.FileMenuRequested += (_, _) => ShowFileMenu();
        // The ribbon's Edit/Delete hole buttons follow the toolbar buttons' enabled state, which every selection path already sets.
        _editHoleButton.EnabledChanged += (_, _) => _ribbon.SetHoleSelectionState(_editHoleButton.Enabled && _deleteHoleButton.Enabled);
        _deleteHoleButton.EnabledChanged += (_, _) => _ribbon.SetHoleSelectionState(_editHoleButton.Enabled && _deleteHoleButton.Enabled);
        _ribbon.CollapseToggleRequested += (_, _) => SetRibbonVisible(_ribbon.Collapsed);
        _ribbon.DesiredHeightChanged += (_, _) => shell.RowStyles[0].Height = _ribbon.DesiredHeight;
        shell.Controls.Add(_ribbon, 0, 0);

        MenuStrip menu = BuildShortcutMenu();
        menu.Dock = DockStyle.Fill;
        shell.Controls.Add(menu, 0, 1);

        ToolStrip tools = new() { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden, BackColor = UiPalette.PanelHeader };
        _newButton.Click += (_, _) => NewProject();
        _demoDefaultsButton.ToolTipText = "Reload complete demo values so Compute is immediately available.";
        _demoDefaultsButton.Click += (_, _) => LoadDemoDefaults();
        _openButton.Click += async (_, _) => await OpenProjectAsync().ConfigureAwait(true);
        _saveButton.Click += async (_, _) => await SaveProjectAsync().ConfigureAwait(true);
        _computeButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _computeButton.ToolTipText = "Compute blast design after project, geometry, geology, drilling, explosive, and cut inputs are complete.";
        _computeButton.Click += (_, _) => Compute();
        _exportButton.Click += (_, _) => ExportSamples();
        _reportButton.Click += (_, _) => ExportReport();
        _workflowButton.ToolTipText = "Open the guided project, geometry, geology, drilling, explosive, charging, delay and compute workflow.";
        _workflowButton.Click += (_, _) => OpenDesignWorkflow();
        _sectionWizardButton.Click += (_, _) => OpenTunnelSectionWizard();
        _measureButton.CheckOnClick = true;
        _measureButton.ToolTipText = "Measure length on the tunnel section. Click once for start and again for end.";
        _measureButton.CheckedChanged += (_, _) =>
        {
            _canvas.SetMeasureMode(_measureButton.Checked);
            if (_measureButton.Checked) ClearDraftToolButtons();
            _statusText.Text = _measureButton.Checked ? "Measure mode: click start point, then end point." : "Measure mode off";
        };
        ConfigureDraftButton(_lineToolButton, CanvasDraftTool.Line, "Line tool: click start point and end point.");
        ConfigureDraftButton(_curveToolButton, CanvasDraftTool.Curve, "Curve tool: click start, control, and end point.");
        ConfigureDraftButton(_circleToolButton, CanvasDraftTool.Circle, "Circle tool: click centre point and radius point.");
        _clearDraftButton.ToolTipText = "Clear temporary drawing construction entities.";
        _clearDraftButton.Click += (_, _) =>
        {
            _canvas.ClearDraftEntities();
            ClearDraftToolButtons();
            _statusText.Text = "Cleared drawing construction entities.";
        };
        _addHoleButton.Enabled = false;
        _addHoleButton.Click += (_, _) => AddHole();
        _editHoleButton.Enabled = false;
        _editHoleButton.Click += (_, _) => EditSelectedHole();
        _deleteHoleButton.Enabled = false;
        _deleteHoleButton.Click += (_, _) => DeleteSelectedHole();
        _undoButton.Enabled = false;
        _redoButton.Enabled = false;
        _undoButton.Click += (_, _) => UndoHoleEdit();
        _redoButton.Click += (_, _) => RedoHoleEdit();
        _patternViewButton.Click += (_, _) => SetCanvasView(CanvasViewMode.Pattern);
        _delayViewButton.Click += (_, _) => SetCanvasView(CanvasViewMode.Delay);
        _chargingViewButton.Click += (_, _) => SetCanvasView(CanvasViewMode.Charging);
        ConfigureDisplayToggle(_gridToggleButton, _showGridMenuItem, CanvasDisplayOptions.Grid, "Grid");
        ConfigureDisplayToggle(_labelsToggleButton, _showHoleLabelsMenuItem, CanvasDisplayOptions.HoleLabels, "Hole labels");
        ConfigureDisplayToggle(_bottomsToggleButton, _showHoleBottomsMenuItem, CanvasDisplayOptions.HoleBottoms, "Hole bottom / toe positions");
        ConfigureDisplayToggle(_delayLabelsToggleButton, _showDetonatorLabelsMenuItem, CanvasDisplayOptions.DetonatorLabels, "Detonator labels");
        ConfigureDisplayToggle(_zoneLinesToggleButton, _showZoneLinesMenuItem, CanvasDisplayOptions.ZoneLines, "Zone / ring connection lines");
        _zoneLinesToggleButton.Checked = true;
        // Standardized grouped toolbar: File | Edit | Holes | Draw | Nav | Action
        ToolStripButton zoomFit = new("⊡ Fit") { ToolTipText = "Zoom to fit (Ctrl+0)" };
        zoomFit.Click += (_, _) => _canvas.ZoomToFit();
        // Shorten labels for compact look; view toggles live in the View menu and canvas overlay.
        _newButton.Text = "New";       _newButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _openButton.Text = "Open";     _openButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _saveButton.Text = "Save";     _saveButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _undoButton.Text = "Undo";     _undoButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _redoButton.Text = "Redo";     _redoButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _addHoleButton.Text = "+ Hole"; _addHoleButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _editHoleButton.Text = "Edit";  _editHoleButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _deleteHoleButton.Text = "Delete";_deleteHoleButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _measureButton.Text = "Measure";  _measureButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _lineToolButton.Text = "/ Line";     _lineToolButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _curveToolButton.Text = "Curve";   _curveToolButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _circleToolButton.Text = "Circle"; _circleToolButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _clearDraftButton.Text = "Clear";  _clearDraftButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _computeButton.Text = "Compute F5"; _computeButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _exportButton.Text = "Export";     _exportButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _reportButton.Text = "Report";    _reportButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
        tools.Items.AddRange(new ToolStripItem[]
        {
            // File
            _newButton, _openButton, _saveButton,
            new ToolStripSeparator(),
            // Action
            _computeButton, _exportButton, _reportButton,
            new ToolStripSeparator(),
            // Holes
            _addHoleButton, _editHoleButton, _deleteHoleButton,
            new ToolStripSeparator(),
            // Edit
            _undoButton, _redoButton,
            new ToolStripSeparator(),
            // Draw / measure tools
            _measureButton, _lineToolButton, _curveToolButton, _circleToolButton, _clearDraftButton,
            new ToolStripSeparator(),
            // Navigation
            zoomFit,
        });
        tools.Dock = DockStyle.Fill;
        shell.Controls.Add(tools, 0, 2);

        SplitContainer main = new()
        {
            Dock = DockStyle.Fill,
            FixedPanel = FixedPanel.Panel2,
            Panel2MinSize = 120,
            SplitterWidth = 5
        };
        // UI-60: model tree docked left of the drawing, resizable by the splitter.
        SplitContainer treeSplit = new()
        {
            Dock = DockStyle.Fill,
            FixedPanel = FixedPanel.Panel1,
            SplitterWidth = 5
        };
        treeSplit.Panel1.Controls.Add(_modelTreePanel);
        treeSplit.Panel2.Controls.Add(main);
        treeSplit.HandleCreated += (_, _) =>
        {
            if (treeSplit.Width > LogicalToDeviceUnits(900))
            {
                treeSplit.Panel1MinSize = LogicalToDeviceUnits(150);
                treeSplit.SplitterDistance = LogicalToDeviceUnits(250);
            }
        };
        shell.Controls.Add(treeSplit, 0, 4);
        _treeSplit = treeSplit;
        WireModelTree();
        // UI-60: step bar between the toolbar and the work area (row 3 was reserved but empty).
        _phaseStrip.SelectedPhaseChanged += (_, phase) =>
        {
            if (_activePhase != phase) SelectPhase(phase);
        };
        shell.RowStyles[3].Height = _phaseStrip.PreferredStripHeight;
        shell.Controls.Add(_phaseStrip, 0, 3);
        _mainSplit = main;
        main.Panel1.Controls.Add(BuildCenterPanel());
        main.Panel2.Controls.Add(_designBasis);
        // Design Basis width in device pixels (raw 315/345 were 96-dpi values: too narrow at 150 %). Apply the default
        // once the split has its real width, and keep the panel at its minimum whenever the split is resized.
        bool basisWidthApplied = false;
        void FitDesignBasis()
        {
            if (main.Panel2Collapsed) return;
            int basisMin = LogicalToDeviceUnits(315);
            int basisWidth = LogicalToDeviceUnits(345);
            if (main.Width <= basisWidth + LogicalToDeviceUnits(300)) return;
            if (main.Panel2MinSize != basisMin) main.Panel2MinSize = basisMin;
            int current = main.Width - main.SplitterDistance - main.SplitterWidth;
            if (!basisWidthApplied || current < basisMin)
            {
                try { main.SplitterDistance = main.Width - (basisWidthApplied ? basisMin : basisWidth) - main.SplitterWidth; }
                catch (InvalidOperationException) { return; }
                basisWidthApplied = true;
            }
        }
        main.HandleCreated += (_, _) => FitDesignBasis();
        main.SizeChanged += (_, _) => FitDesignBasis();
        Shown += (_, _) => { basisWidthApplied = false; FitDesignBasis(); };

        StatusStrip status = new() { Renderer = new TechnicalStatusRenderer(), BackColor = TechnicalChrome.StatusBar, ForeColor = Color.White };
        _statusText.Spring = true;
        _statusText.TextAlign = ContentAlignment.MiddleLeft;
        status.Items.Add(_statusText);
        BuildStatusSegments(status);
        // UI-31: the three panels around the drawing can be switched off to give it the window.
        status.ShowItemToolTips = true;
        ConfigurePanelToggle(_ribbonPanelToggle, "Show or hide the ribbon (Ctrl+F1)", SetRibbonVisible);
        ConfigurePanelToggle(_tablesPanelToggle, "Show or hide the tables below the drawing (Ctrl+F2)", visible => SetTablesVisible(visible));
        ConfigurePanelToggle(_basisPanelToggle, "Show or hide the Design Basis panel (Ctrl+F3)", SetDesignBasisVisible);
        ConfigurePanelToggle(_modelTreeToggle, "Show or hide the Model Tree (Ctrl+F4)", visible => SetModelTreeVisible(visible));
        status.Items.AddRange([_modelTreeToggle, _ribbonPanelToggle, _tablesPanelToggle, _basisPanelToggle]);
        foreach (ToolStripItem item in status.Items) item.ForeColor = Color.White;
        status.SizeChanged += (_, _) => FitStatusSegments(status);
        _statusText.TextChanged += (_, _) => FitStatusSegments(status);
        status.Dock = DockStyle.Fill;
        // Row height follows the status font instead of a fixed 22px (clipped text at >100% scaling).
        shell.RowStyles[5].Height = Math.Max(22, status.GetPreferredSize(Size.Empty).Height);
        shell.Controls.Add(status, 0, 5);
        MainMenuStrip = menu;
        if (UserPreferences.RibbonCollapsed) SetRibbonVisible(false);
        if (!UserPreferences.DesignBasisVisible) SetDesignBasisVisible(false);
        if (UserPreferences.TablesVisible == false) SetTablesVisible(false);
        if (UserPreferences.ModelTreeVisible == false) SetModelTreeVisible(false);
    }

    private void BuildStatusSegments(StatusStrip status)
    {
        _cursorStatus.Width = TextRenderer.MeasureText("X -000.000   Y -000.000 m", status.Font).Width + 8;
        _cursorStatus.ToolTipText = "Cursor position on the drawing (m)";
        _checksStatus.Click += (_, _) => SelectBottomTab("Warnings");
        _checksStatus.Margin = new Padding(0, 3, 0, 2);
        _checksStatus.ForeColor = Color.White;
        // Dropped first when the window is narrow: method, selection, cursor, checks, state.
        ToolStripItem[] order = [_cursorStatus, _selectionStatus, _checksStatus, _methodStatus, _stateStatus];
        foreach (ToolStripItem item in order)
        {
            ToolStripSeparator separator = new() { AutoSize = true };
            status.Items.Add(separator);
            status.Items.Add(item);
            item.ForeColor = Color.White;
            _statusSegments.Add((item, separator));
        }
        _methodStatus.ToolTipText = "Design method and rock class";
    }

    /// <summary>Hides the readout segments, least important first, until the toggles and a message stub still fit.</summary>
    private void FitStatusSegments(StatusStrip status)
    {
        // UI-20: the message keeps the room it needs (up to 360 px) before the readouts; at 1366 x 768 a fixed
        // 160 px slot cut "Computed. Model ..." after a dozen letters while method and time stayed.
        int message = Math.Clamp(TextRenderer.MeasureText(_statusText.Text, status.Font).Width + LogicalToDeviceUnits(12),
            LogicalToDeviceUnits(160), LogicalToDeviceUnits(360));
        int needed = status.Items.OfType<ToolStripButton>().Sum(b => b.GetPreferredSize(Size.Empty).Width + b.Margin.Horizontal)
            + message;
        foreach ((ToolStripItem item, ToolStripSeparator? sep) in _statusSegments)
        {
            item.Visible = true;
            if (sep is not null) sep.Visible = true;
        }
        int[] dropOrder = [3, 1, 0, 2, 4];
        int total = _statusSegments.Sum(g => g.Item.GetPreferredSize(Size.Empty).Width + g.Item.Margin.Horizontal + 8);
        foreach (int index in dropOrder)
        {
            if (needed + total <= status.ClientSize.Width) break;
            (ToolStripItem item, ToolStripSeparator? sep) = _statusSegments[index];
            total -= item.GetPreferredSize(Size.Empty).Width + item.Margin.Horizontal + 8;
            item.Visible = false;
            if (sep is not null) sep.Visible = false;
        }
    }

    private void SetModelTreeVisible(bool visible, bool remember = true)
    {
        if (_treeSplit is not null) _treeSplit.Panel1Collapsed = !visible;
        _modelTreeToggle.Checked = visible;
        if (remember) UserPreferences.ModelTreeVisible = visible;
    }

    /// <summary>UI-60: double-click on an input node opens its dialog; a zone node filters the Drillhole Schedule.</summary>
    private void WireModelTree()
    {
        CheckBox Layer(string text, CanvasDisplayOptions option)
        {
            CheckBox box = new() { Text = text, Checked = _canvas.HasDisplayOption(option) };
            box.CheckedChanged += (_, _) => { if (_canvas.HasDisplayOption(option) != box.Checked) _canvas.SetDisplayOption(option, box.Checked); };
            _canvas.DisplayOptionsChanged += (_, _) => box.Checked = _canvas.HasDisplayOption(option);
            // The canvas gets its start-up options after this runs; read them again when the tree is shown.
            _modelTreePanel.VisibleChanged += (_, _) => box.Checked = _canvas.HasDisplayOption(option);
            Shown += (_, _) => box.Checked = _canvas.HasDisplayOption(option);
            return box;
        }
        _modelTreePanel.SetLayerControls([
            Layer("Hole IDs", CanvasDisplayOptions.HoleLabels), Layer("Delays", CanvasDisplayOptions.DetonatorLabels),
            Layer("Zone lines", CanvasDisplayOptions.ZoneLines), Layer("Lookout", CanvasDisplayOptions.LookoutLines),
            Layer("Damage zones", CanvasDisplayOptions.DamageContour), Layer("Grid", CanvasDisplayOptions.Grid)]);
        _modelTreePanel.NodeActivated += (_, key) =>
        {
            switch (key)
            {
                case "round": OpenProjectSettings(); break;
                case "section": OpenTunnelSectionWizard(); break;
                case "rock": OpenRockMassQuality(); break;
                case "drilling": OpenDrillingEquipmentDialog(); break;
                case "explosive": OpenExplosiveProductDialog(); break;
                case "timing": OpenDetonatorDelayDialog(); break;
                case "holes": SelectBottomTab("Drillhole Schedule"); break;
                case "sheets": SelectPhase(DesignPhase.RoundSheet); break;
            }
        };
        _modelTreePanel.ZoneSelected += (_, zone) =>
        {
            _zoneFilter = zone;
            ApplyZoneFilter();
            if (zone is not null) SelectBottomTab("Drillhole Schedule");
        };
    }

    /// <summary>Shows only the holes of the zone chosen in the model tree (null = all). Rows are hidden, not removed.</summary>
    private void ApplyZoneFilter()
    {
        if (_zoneFilter is { } zone && (_design is null || !_design.Pattern.Holes.Any(h => h.Group == zone))) _zoneFilter = null;
        if (_schedule.Rows.Count == 0) return;
        _schedule.CurrentCell = null; // a row that holds the current cell cannot be hidden
        int shown = 0;
        foreach (DataGridViewRow row in _schedule.Rows)
        {
            bool show = _zoneFilter is null || (row.Tag is BlastHole h && h.Group == _zoneFilter);
            if (row.Visible != show) row.Visible = show;
            if (show) shown++;
        }
        _statusText.Text = _zoneFilter is { } z
            ? $"Drillhole Schedule filtered to {ModelTreePanel.ZoneName(z)}: {shown} of {_schedule.Rows.Count} holes. Select another model-tree node to clear."
            : "Drillhole Schedule: all holes shown.";
    }

    private static void ConfigurePanelToggle(ToolStripButton button, string toolTip, Action<bool> apply)
    {
        button.DisplayStyle = ToolStripItemDisplayStyle.Text;
        button.ToolTipText = toolTip;
        button.Checked = true;
        button.Click += (_, _) => apply(!button.Checked);
    }

    private void SetRibbonVisible(bool visible)
    {
        _ribbon.Collapsed = !visible;
        _ribbonPanelToggle.Checked = visible;
        UserPreferences.RibbonCollapsed = !visible;
    }

    private int _designBasisWidth;

    private void SetDesignBasisVisible(bool visible)
    {
        if (_mainSplit is { } split && split.Panel2Collapsed == visible)
        {
            // Keep the width the user had (also one set by dragging the splitter) and put it back on show.
            if (!visible) _designBasisWidth = split.Width - split.SplitterDistance - split.SplitterWidth;
            split.Panel2Collapsed = !visible;
            if (visible && _designBasisWidth > 0)
            {
                int distance = split.Width - _designBasisWidth - split.SplitterWidth;
                if (distance >= split.Panel1MinSize && split.Width - distance - split.SplitterWidth >= split.Panel2MinSize)
                    split.SplitterDistance = distance;
            }
        }
        _basisPanelToggle.Checked = visible;
        UserPreferences.DesignBasisVisible = visible;
    }

    /// <summary>remember = false: shown or hidden by the program, not chosen by the user.</summary>
    private void SetTablesVisible(bool visible, bool remember = true)
    {
        if (_centerSplit is not null && _centerSplit.Panel2Collapsed == visible)
        {
            _centerSplit.Panel2Collapsed = !visible;
            if (visible) _applyCenterSplit?.Invoke();
        }
        _tablesPanelToggle.Checked = visible;
        if (remember) UserPreferences.TablesVisible = visible;
    }

    protected override void OnShown(EventArgs e)
    {
        if (UserPreferences.LastError is { } preferencesError)
            _statusText.Text = $"Your saved window layout could not be read, defaults are used: {preferencesError}";
        if (!UnattendedMode) BeginInvoke(() => _ = RunCommandAsync("Recover Unsaved Work", () => OpenRecoveryAsync(atStart: true)));
        // First use on a short window: the tables would leave the drawing only a strip. "Tables" brings them back.
        if (UserPreferences.TablesVisible is null && _centerSplit is { Panel2Collapsed: false } split &&
            split.Panel1.Height < 20 * _holeCountStrip.Font.Height)
        {
            SetTablesVisible(false, remember: false);
            _statusText.Text = "Small window: tables hidden. Use Tables (Ctrl+F2) to show them.";
        }
        // UI-60: a narrow window keeps the width for the drawing; the toggle brings the tree back. At 1366 logical
        // px or more there is room for tree, drawing and Design Basis side by side (1200: a 1920 px laptop at 150 % is 1280).
        if (UserPreferences.ModelTreeVisible is null && ClientSize.Width < LogicalToDeviceUnits(1200))
            SetModelTreeVisible(false, remember: false);
        base.OnShown(e);
        ShowStartPageAtLaunch();
    }

    private async void OnRibbonCommand(object? sender, string command)
    {
        switch (command)
        {
            case RibbonCommands.NewProject:
                NewProject();
                break;
            case RibbonCommands.Open:
                await OpenProjectAsync().ConfigureAwait(true);
                break;
            case RibbonCommands.Save:
                await SaveProjectAsync().ConfigureAwait(true);
                break;
            case RibbonCommands.SaveAs:
                await SaveProjectAsAsync().ConfigureAwait(true);
                break;
            case RibbonCommands.Recent:
                ShowRecentProjects();
                break;
            case RibbonCommands.NewFromTemplate:
                OpenStartFromTemplate();
                break;
            case RibbonCommands.SaveAsTemplate:
                SaveAsTemplate();
                break;
            case RibbonCommands.DemoDefaults:
                LoadDemoDefaults();
                break;
            case RibbonCommands.Recover:
                await OpenAutosaveRecoveryAsync().ConfigureAwait(true);
                break;
            case RibbonCommands.ProjectInformation:
                OpenProjectInformationDialog();
                break;
            case RibbonCommands.Preferences:
            case RibbonCommands.ProjectSettings:
                OpenProjectSettings();
                break;
            case RibbonCommands.Exit:
                Close();
                break;
            case RibbonCommands.Print:
                PrintRoundSheet();
                break;
            case RibbonCommands.PrintPreview:
            case RibbonCommands.RoundSheet:
                SelectPhase(DesignPhase.RoundSheet);
                break;
            case RibbonCommands.Undo:
                UndoHoleEdit();
                break;
            case RibbonCommands.Redo:
                RedoHoleEdit();
                break;
            case RibbonCommands.DisplayOptions:
                OpenApplicationOptions();
                break;
            case RibbonCommands.ZoomFit:
                _canvas.ZoomToFit();
                break;
            case RibbonCommands.ZoomIn:
                _canvas.ZoomBy(1.25f);
                break;
            case RibbonCommands.ZoomOut:
                _canvas.ZoomBy(0.8f);
                break;
            case RibbonCommands.ProjectSummary:
                RefreshDesignBasis();
                _statusText.Text = "Project summary refreshed in the right design-basis panel.";
                break;
            case RibbonCommands.StandardProfile:
            case RibbonCommands.EditDimensions:
                OpenTunnelSectionWizard();
                break;
            case RibbonCommands.ClearCanvas:
                ClearDesignCanvas();
                break;
            case RibbonCommands.TunnelInclination:
                OpenTunnelOrientation();
                break;
            case RibbonCommands.AddDimension:
            case RibbonCommands.Measure:
                ShowDesignView();
                _measureButton.Checked = true;
                _canvas.SetMeasureMode(true);
                _statusText.Text = "Measure/dimension: click two points on the tunnel section.";
                break;
            case RibbonCommands.SectionView:
                ToggleSectionView();
                break;
            case RibbonCommands.StagedExcavation:
                OpenStagedExcavation();
                break;
            case RibbonCommands.Line:
                ActivateDraftTool(CanvasDraftTool.Line);
                _statusText.Text = "Line tool: click start point and end point.";
                break;
            case RibbonCommands.Arc:
                ActivateDraftTool(CanvasDraftTool.Curve);
                _statusText.Text = "Arc tool: click start, control, and end point.";
                break;
            case RibbonCommands.Circle:
                ActivateDraftTool(CanvasDraftTool.Circle);
                _statusText.Text = "Circle tool: click centre point and radius point.";
                break;
            case RibbonCommands.AreaCalculation:
            case RibbonCommands.Advance:
            case RibbonCommands.ContourQuality:
                SelectPhase(DesignPhase.Profile);
                break;
            case RibbonCommands.RockClass:
            case RibbonCommands.RockMassQuality:
                OpenRockMassQuality();
                break;
            case RibbonCommands.Rmr:
            case RibbonCommands.RockType:
            case RibbonCommands.Groundwater:
            case RibbonCommands.RockProperties:
                OpenGeologyModelDialog();
                break;
            case RibbonCommands.QLogging:
                OpenQSystemLoggingFromPanel();
                break;
            case RibbonCommands.CutMethod:
            case RibbonCommands.CutTemplate:
                SelectPhase(DesignPhase.Pattern);
                break;
            case RibbonCommands.HoleDiameter:
            case RibbonCommands.Relief:
            case RibbonCommands.MaxDepth:
            case RibbonCommands.Lookout:
            case RibbonCommands.Equipment:
                OpenDrillingEquipmentDialog();
                break;
            case RibbonCommands.DrillingDetails:
                OpenDrillingEquipmentDialog();
                break;
            case RibbonCommands.ExplosiveDetails:
                OpenExplosiveProductDialog();
                break;
            case RibbonCommands.FiringDetails:
                OpenDetonatorDelayDialog();
                break;
            case RibbonCommands.AddHole:
                AddHole();
                break;
            case RibbonCommands.HolesOnLine:
                StartHoleOnLineTool();
                break;
            case RibbonCommands.EditHole:
                EditSelectedHole();
                break;
            case RibbonCommands.DeleteHole:
                DeleteSelectedHole();
                break;
            case RibbonCommands.ZoneTable:
                SelectBottomTab("Blast Parameters");
                break;
            case RibbonCommands.ChargingTable:
                SelectBottomTab("Charging");
                break;
            case RibbonCommands.DelayTable:
                SelectBottomTab("Delays");
                break;
            case RibbonCommands.ExplosiveLibrary:
                OpenExplosiveProductDialog();
                break;
            case RibbonCommands.ImportExplosives:
                ImportExplosiveCsv();
                break;
            case RibbonCommands.ExportExplosives:
                ExportExplosiveCsv();
                break;
            case RibbonCommands.ImportDetonatorSeries:
                ImportDetonatorSeriesCsv();
                break;
            case RibbonCommands.QuickStart:
                HelpFiles.Open(this, HelpFiles.QuickStart);
                break;
            case RibbonCommands.ImportRockUnits:
                ImportNepalRockCsv();
                break;
            case RibbonCommands.ExportRockUnits:
                ExportNepalRockCsv();
                break;
            case RibbonCommands.ZoneChargingTable:
            case RibbonCommands.ContourMode:
                OpenChargingModelDialog();
                break;
            case RibbonCommands.ChargeColours:
            case RibbonCommands.ColumnSketches:
                SelectPhase(DesignPhase.Charging);
                SetCanvasView(CanvasViewMode.Charging);
                break;
            case RibbonCommands.DetonatorStock:
            case RibbonCommands.DetonatorSystem:
            case RibbonCommands.MaxChargeDelay:
            case RibbonCommands.PpvPresets:
                OpenDetonatorDelayDialog();
                break;
            case RibbonCommands.FiringSimulation:
            case RibbonCommands.Step:
            case RibbonCommands.DelayLabels:
            case RibbonCommands.SequenceLines:
            case RibbonCommands.Mono:
                SelectPhase(DesignPhase.Timing);
                SetCanvasView(CanvasViewMode.Delay);
                break;
            case RibbonCommands.FiringSequence:
            case RibbonCommands.BlastSimulation:
                ShowSimulationTab();
                break;
            case RibbonCommands.Compute:
                Compute();
                break;
            case RibbonCommands.OutputPage:
                ShowOutputPage();
                break;
            case RibbonCommands.DesignView:
                ShowDesignView();
                break;
            case RibbonCommands.ReportGenerator:
                ExportReport();
                break;
            case RibbonCommands.ExportPdf:
                ExportOutputPagePdf();
                break;
            case RibbonCommands.ExportDxf:
                ExportDxf();
                break;
            case RibbonCommands.CsvSet:
                ExportCsvSet();
                break;
            case RibbonCommands.Schedules:
                SelectTab(_bottomTabs, "Drillhole Schedule");
                break;
            case RibbonCommands.MethodTrace:
                SelectTab(_bottomTabs, "Method Trace");
                break;
            case RibbonCommands.Warnings:
                SelectTab(_bottomTabs, "Warnings");
                break;
            case RibbonCommands.PredictedOutcomes:
                ShowConsumptionSummary();
                break;
            case RibbonCommands.FieldResults:
                SelectTab(_bottomTabs, FieldResultsTabName);
                break;
            case RibbonCommands.Documentation:
                using (GettingStartedDialog gettingStarted = new()) gettingStarted.ShowDialog(this);
                break;
            case RibbonCommands.ReportProblem:
                ReportProblem();
                break;
            case RibbonCommands.About:
                ShowAbout();
                break;
            case RibbonCommands.Approval:
                OpenApprovalDialog();
                break;
            default:
                // UI-37: a button without an action is a defect, never a "planned" notice.
                ReportCommandFailure(command, new InvalidOperationException($"The ribbon command '{command}' has no action."));
                break;
        }
    }

    private static void SetSplitterDistanceSafe(SplitContainer split, int desired)
    {
        if (split.Width <= 0) return;
        int min = split.Panel1MinSize;
        int max = Math.Max(min, split.Width - split.Panel2MinSize - split.SplitterWidth);
        split.SplitterDistance = Math.Clamp(desired, min, max);
    }

    private void ConfigureDraftButton(ToolStripButton button, CanvasDraftTool tool, string statusText)
    {
        button.CheckOnClick = true;
        button.ToolTipText = statusText;
        button.CheckedChanged += (_, _) =>
        {
            if (!button.Checked) return;
            ActivateDraftTool(tool);
            _statusText.Text = statusText;
        };
    }

    private void ConfigureDisplayToggle(ToolStripButton button, ToolStripMenuItem menuItem, CanvasDisplayOptions option, string label)
    {
        button.CheckOnClick = true;
        button.DisplayStyle = ToolStripItemDisplayStyle.Text;
        button.ToolTipText = $"Show or hide {label.ToLowerInvariant()} on the drawing canvas.";
        bool initial = _canvas.HasDisplayOption(option);
        button.Checked = initial;
        menuItem.Checked = initial;

        button.CheckedChanged += (_, _) => ApplyCanvasDisplayOption(option, button.Checked, label, menuItem);
        menuItem.CheckedChanged += (_, _) =>
        {
            if (button.Checked != menuItem.Checked) button.Checked = menuItem.Checked;
            else ApplyCanvasDisplayOption(option, menuItem.Checked, label, menuItem);
        };
    }

    private void ApplyCanvasDisplayOption(CanvasDisplayOptions option, bool enabled, string label, ToolStripMenuItem menuItem)
    {
        _canvas.SetDisplayOption(option, enabled);
        if (menuItem.Checked != enabled) menuItem.Checked = enabled;
        _statusText.Text = $"{label}: {(enabled ? "shown" : "hidden")}";
    }

    private void ActivateDraftTool(CanvasDraftTool tool)
    {
        _measureButton.Checked = false;
        _lineToolButton.Checked = tool == CanvasDraftTool.Line;
        _curveToolButton.Checked = tool == CanvasDraftTool.Curve;
        _circleToolButton.Checked = tool == CanvasDraftTool.Circle;
        _canvas.SetDraftTool(tool);
    }

    private void ClearDraftToolButtons()
    {
        _lineToolButton.Checked = false;
        _curveToolButton.Checked = false;
        _circleToolButton.Checked = false;
        _canvas.SetDraftTool(CanvasDraftTool.None);
    }

    // Esc cancels whichever tool is active and returns to Select mode.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if ((keyData & Keys.Control) == Keys.Control)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key >= Keys.D1 && key <= Keys.D6)
            {
                SelectPhase((DesignPhase)(key - Keys.D0));
                return true;
            }
            if (ZoomByKey(key)) return true;
        }

        switch (keyData)
        {
            case Keys.Control | Keys.F1:
                SetRibbonVisible(_ribbon.Collapsed);
                return true;
            case Keys.Control | Keys.F2:
                SetTablesVisible(!_tablesPanelToggle.Checked);
                return true;
            case Keys.Control | Keys.F3:
                SetDesignBasisVisible(!_basisPanelToggle.Checked);
                return true;
            case Keys.Control | Keys.F4:
                SetModelTreeVisible(!_modelTreeToggle.Checked);
                return true;
        }

        if (keyData == Keys.Escape)
        {
            CancelActiveTool();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void SelectPhase(DesignPhase phase)
    {
        _activePhase = phase;
        if (_phaseStrip.SelectedPhase != phase)
        {
            _phaseStrip.SelectedPhase = phase;
        }
        _ribbon.SelectPhaseSilently(phase);

        _input = ReadInput();
        if (_designStale && CanComputeFromFields())
        {
            Compute();
        }

        _reportPreview.Visible = false;
        _canvas.Visible = true;
        if (_canvasOverlay is not null) _canvasOverlay.Visible = true;

        switch (phase)
        {
            case DesignPhase.Profile:
                _canvas.LoadSection(_input, zoomToFit: false);
                SetCanvasView(CanvasViewMode.Pattern);
                break;
            case DesignPhase.Rock:
            case DesignPhase.Pattern:
                _outputPage.SelectMode("Model");
                SetCanvasView(CanvasViewMode.Pattern);
                break;
            case DesignPhase.Charging:
                _outputPage.SelectMode("Model");
                SelectTab(_bottomTabs, "Charging");
                SetCanvasView(CanvasViewMode.Charging);
                break;
            case DesignPhase.Timing:
                _outputPage.SelectMode("Model");
                SelectTab(_bottomTabs, "Delays");
                SetCanvasView(CanvasViewMode.Delay);
                break;
            case DesignPhase.RoundSheet:
                _outputPage.SelectMode("Round Sheet");
                break;
        }

        RefreshDesignBasis();
        _statusText.Text = $"Phase {(int)phase}: {phase.DisplayName()}";
    }

    private void CancelActiveTool()
    {
        _measureButton.Checked = false;
        ClearDraftToolButtons();
        _canvas.SetMeasureMode(false);
        _canvas.SetDraftTool(CanvasDraftTool.None);
        _statusText.Text = "Tool cancelled.";
    }

    // Right-click on canvas: show hole or canvas context menu.
    private void OnCanvasRightClick(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right) return;
        BlastHole? hit = _canvas.TryHitHole(e.Location);
        ContextMenuStrip ctx = hit is not null ? BuildHoleContextMenu(hit) : BuildCanvasEmptyContextMenu();
        ctx.Show(_canvas, e.Location);
    }

    private ContextMenuStrip BuildHoleContextMenu(BlastHole hole)
    {
        ContextMenuStrip ctx = new();
        ctx.Items.Add($"Hole {hole.HoleId}  ({hole.Group})").Enabled = false;
        ctx.Items.Add(new ToolStripSeparator());
        ctx.Items.Add("Edit hole...", null, (_, _) => { SelectHole(hole); EditSelectedHole(); });
        ctx.Items.Add("Delete hole",  null, (_, _) => { SelectHole(hole); DeleteSelectedHole(); });
        ctx.Items.Add(new ToolStripSeparator());
        ctx.Items.Add("Copy hole position", null, (_, _) =>
            Clipboard.SetText($"{hole.HoleId}\t{hole.X:F3}\t{hole.Y:F3}"));
        return ctx;
    }

    private ContextMenuStrip BuildCanvasEmptyContextMenu()
    {
        ContextMenuStrip ctx = new();
        ctx.Items.Add("Add hole...",       null, (_, _) => AddHole());
        ctx.Items.Add("Hole on line...",   null, (_, _) => StartHoleOnLineTool());
        ctx.Items.Add(new ToolStripSeparator());
        ctx.Items.Add("Zoom fit",          null, (_, _) => _canvas.ZoomToFit());
        ctx.Items.Add(new ToolStripMenuItem("Section view", null, (_, _) => ToggleSectionView())
        {
            Checked = _canvas.SectionViewEnabled,
            ShortcutKeyDisplayString = "F7",
            ToolTipText = "Drag the H-H / V-V lines to move the section planes"
        });
        ctx.Items.Add(new ToolStripSeparator());
        ctx.Items.Add("Pattern view",      null, (_, _) => SetCanvasView(CanvasViewMode.Pattern));
        ctx.Items.Add("Charging view",     null, (_, _) => SetCanvasView(CanvasViewMode.Charging));
        ctx.Items.Add("Delay view",        null, (_, _) => SetCanvasView(CanvasViewMode.Delay));
        return ctx;
    }

    private void OpenWorkflowStep(int index)
    {
        switch (index)
        {
            case 0:
                OpenProjectInformationDialog();
                break;
            case 1:
                OpenTunnelSectionWizard();
                break;
            case 2:
                OpenGeologyModelDialog();
                break;
            case 3:
                OpenDrillingExplosiveWorkflow();
                break;
            case 4:
                OpenDetonatorDelayDialog();
                break;
            case 5:
                SelectBottomTab("Warnings");
                break;
            default:
                OpenDesignWorkflow();
                break;
        }

        RefreshComputeState();
    }

    private void WireDesignBasisPanel()
    {
        _designBasis.ProjectEditRequested += (_, _) => OpenProjectSettings();
        _designBasis.SectionEditRequested += (_, _) => OpenTunnelSectionWizard();
        _designBasis.RockEditRequested += (_, _) => OpenRockMassQuality();
        _designBasis.DrillingEditRequested += (_, _) => OpenDrillingEquipmentDialog();
        _designBasis.ExplosiveEditRequested += (_, _) => OpenExplosiveProductDialog();
        _designBasis.FiringEditRequested += (_, _) => OpenDetonatorDelayDialog();
        _designBasis.ResultsRequested += (_, _) => SelectBottomTab("Blast Parameters");
        _designBasis.PredictedRequested += (_, _) => SelectBottomTab("Warnings");
        _designBasis.ValueChanged += (_, e) => ApplyDesignBasisValue(e);
    }

    private void ApplyDesignBasisValue(DesignBasisValueChangedEventArgs change)
    {
        _input = ReadInput();
        switch (change.Key)
        {
            case "Advance": _input.Advance = change.Value; break;
            case "HoleDiameter": _input.HoleDiameter = change.Value; break;
            case "MaxPracticalDepth": _input.MaxPracticalDepth = change.Value; break;
            case "LookoutAngle": _input.LookoutAngle = change.Value; break;
            case "MaxChargePerDelay": _input.MaxChargePerDelay = change.Value; break;
            default: return;
        }
        ApplyInputToFields(_input);
        MarkDesignStale($"{change.Key} updated from Design Basis.");
    }

    private void SelectLeftTab(string tabText)
    {
        SelectTab(_leftTabs, tabText);
        _statusText.Text = $"Opened {tabText}";
    }

    private void SelectBottomTab(string tabText)
    {
        tabText = tabText switch
        {
            "Summary" => "Method Trace",
            "Charging & Firing" => "Blast Parameters",
            _ => tabText
        };
        SelectTab(_bottomTabs, tabText);
        _statusText.Text = $"Opened {tabText}";
    }

    private void SelectTab(TabControl tabs, string tabText)
    {
        if (ReferenceEquals(tabs, _bottomTabs) && !_tablesPanelToggle.Checked) SetTablesVisible(true, remember: false);
        foreach (TabPage page in tabs.TabPages)
        {
            if (page.Text.Equals(tabText, StringComparison.OrdinalIgnoreCase) ||
                page.Text.Contains(tabText, StringComparison.OrdinalIgnoreCase))
            {
                tabs.SelectedTab = page;
                return;
            }
        }
    }

    private void OpenApplicationOptions()
    {
        using ApplicationOptionsDialog dialog = new(_canvas.DisplayOptions, Math.Max(1, _autosaveTimer.Interval / 60000));
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _canvas.SetDisplayOptions(dialog.DisplayOptions);
        _autosaveTimer.Interval = dialog.AutosaveMinutes * 60 * 1000;
        _statusText.Text = "Application display and autosave options updated.";
    }

    private void ClearDesignCanvas()
    {
        if (_design is null && _canvas.GetConstructionEntities().Count == 0)
        {
            _statusText.Text = "There is no blast pattern to clear.";
            return;
        }
        int manual = _design?.Pattern.Holes.Count(h => h.IsManual) ?? 0;
        string edits = manual > 0 ? $" {manual} manually edited holes are lost." : "";
        if (Ask("clear-canvas", $"Clear the blast pattern and the drawn lines?{edits}\n\nThis cannot be undone. The inputs stay.",
                "Clear Canvas", MessageBoxButtons.YesNo, DialogResult.Yes) != DialogResult.Yes) return;

        _design = null;
        _designStale = false;
        _outputPage.SetStale(false);
        _selectedHole = null;
        ClearUndoRedo();
        ClearDesignTables();
        _canvas.LoadDesign(null);
        _canvas.LoadSection(_input, zoomToFit: true);
        _canvas.ClearDraftEntities();
        FillConstructionSchedule();
        _outputPage.SelectMode("Model");
        UpdateHoleCountStrip();
        UpdateModelTree();
        MarkDirty();
        RefreshComputeState();
        _statusText.Text = "Blast pattern cleared. The confirmed tunnel section remains available.";
    }

    /// <summary>Empties every table and list that shows results of a design.</summary>
    private void ClearDesignTables()
    {
        _schedule.Columns.Clear();
        _blastParameterGrid.Columns.Clear();
        _chargingGrid.Columns.Clear();
        _zoneOutputGrid.Columns.Clear();
        _delayGrid.Columns.Clear();
        _summary.Items.Clear();
        ClearWarningsGrid();
        _estimate.Items.Clear();
        _reportPreview.DocumentText = "";
        _addHoleButton.Enabled = false;
        _editHoleButton.Enabled = false;
        _deleteHoleButton.Enabled = false;
    }

    private void OpenTunnelOrientation()
    {
        using TunnelOrientationDialog dialog = new(_input);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _input.GradientPercent = dialog.GradientPercent;
        _input.AzimuthDegrees = dialog.AzimuthDegrees;
        MarkDesignStale("Tunnel orientation updated.");
    }

    private void OpenStagedExcavation()
    {
        using StagedExcavationDialog dialog = new(_input.ExcavationMethod);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _input.ExcavationMethod = dialog.ExcavationMethod;
        MarkDesignStale("Excavation concept saved. Version 1.0 still computes a full-face pattern.");
    }

    private void OpenRockMassQuality()
    {
        _input = ReadInput();
        using RockMassQualityDialog dialog = new(_input);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _input = dialog.Result;
        ApplyInputToFields(_input);
        MarkDesignStale($"Rock mass {BlastabilityMapper.DescribeRockClass(_input.RockMassQualityClass)} applied.");
    }

    private void ShowOutputPage()
    {
        if (_design is null)
        {
            MessageBox.Show(this, "Compute a blast design before opening the Round Sheet.", "Round Sheet", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _outputPage.LoadDesign(_design, _designStale);
        _outputPage.SelectMode("Round Sheet");
        _statusText.Text = _designStale ? "Round Sheet - stale, recompute required." : "Round Sheet";
    }

    private void ShowSimulationTab()
    {
        if (_design is null)
        {
            MessageBox.Show(this, "Compute a blast design before opening the simulation.", "Simulation", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _outputPage.LoadDesign(_design, _designStale);
        _outputPage.SelectMode(OutputPageControl.SimulationTabName);
        _statusText.Text = _designStale ? "Simulation - stale, recompute required." : "Simulation";
    }

    private void ShowDesignView()
    {
        _outputPage.SelectMode("Model");
        _statusText.Text = "Model";
    }

    private void MarkDesignStale(string status)
    {
        if (_design is not null) _designStale = true;
        _outputPage.SetStale(_designStale);
        MarkDirty();
        RefreshComputeState();
        _statusText.Text = status + (_designStale ? " Recompute required." : "");
    }

    private void ShowConsumptionSummary()
    {
        if (_design is null)
        {
            SelectLeftTab("Estimate");
            MessageBox.Show(this, "Compute a blast design first to show explosive and drilling consumption.", "Consumption", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        MessageBox.Show(
            this,
            $"Total explosive: {_design.TotalExplosiveKg:F2} kg\nSpecific charge: {_design.SpecificCharge:F2} kg/m³\nTotal drilling: {_design.TotalDrillingMetres:F1} m\nSpecific drilling: {_design.SpecificDrilling:F2} m/m³\nMax charge per delay: {_design.MaxChargePerDelayActual:F2} kg",
            "Consumption",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void ShowValidationResult()
    {
        ValidationResult result = DesignEngine.Validate(ReadInput());
        if (result.IsValid)
        {
            MessageBox.Show(this, "Inputs are valid for computation.", "Input Validation", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ShowRequiredInputWorkflowPrompt(result);
    }

    private void OpenQSystemLoggingFromPanel()
    {
        _input = ReadInput();
        using QSystemLoggingDialog dialog = new(_input);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        _input.RQD = dialog.Rqd;
        _input.Jn = dialog.Jn;
        _input.Jr = dialog.Jr;
        _input.Ja = dialog.Ja;
        _input.Jw = dialog.Jw;
        _input.SRF = dialog.Srf;
        _input.QValue = dialog.QValue;
        _input.SprClass = dialog.MappedClass;
        _input.RockMassQualityBasis = RockBasis.Q; // ENG-28: Q logging makes Q the governing basis
        _input.RockMassQualityClass = BlastabilityMapper.RockClassFromQ(dialog.QValue);
        _designStale = _design is not null;
        ApplyInputToFields(_input);
        MarkDirty();
        RefreshComputeState();
        _statusText.Text = $"Q logging applied: Q={dialog.QValue:0.###}, blastability {dialog.MappedClass}.";
    }

    private void ApplyDefaultDrawingView()
    {
        _chkInfoIds.Checked = true;
        _chkInfoDelayNums.Checked = true;
        _chkInfoZoneLines.Checked = true;
        _chkInfoGrid.Checked = false;
        _chkInfoChargeColour.Checked = false;
        _chkInfoLookout.Checked = false;
        SetCanvasView(CanvasViewMode.Pattern);
        _statusText.Text = "Default drawing view: hole IDs, delay labels, and zone lines shown.";
    }

    // Returns the tooltip-enabling helper so builders can inline it:
    // AddRow(t, "Label", Tip(TextField("Key", val), "Units · range · hint."))
    private T Tip<T>(T ctrl, string text) where T : Control
    {
        _toolTip.SetToolTip(ctrl, text);
        return ctrl;
    }

    private Control BuildCenterPanel()
    {
        Panel workspace = new() { Dock = DockStyle.Fill };
        // A fixed SplitterDistance=580 assumed a tall window; on a short screen (e.g. 1536x864
        // at 125% DPI, ~830px of usable height after the ribbon/status bar) that pinned nearly
        // all the space to the canvas and squeezed the bottom schedule panel down to its
        // minimum, hiding "Pop out"/"Print / PDF" and every grid row. Size it as a remembered
        // ratio of the actual available height instead, with a sensible minimum for both panes.
        const int bottomPanelMinHeight = 160;
        const int canvasMinHeight = 220;
        SplitContainer split = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        _centerSplit = split;
        _applyCenterSplit = ApplySplitterRatio;
        bool userAdjustedSplitter = false;
        bool applyingProgrammatically = false;
        bool dragging = false;
        void ApplySplitterRatio()
        {
            if (split.Height <= split.SplitterWidth || split.Panel2Collapsed) return;
            applyingProgrammatically = true;
            try { ApplySplitterRatioCore(); }
            // A very short window (minimised, or shrunk below the two minimum heights) made SplitContainer reject
            // the distance and the unhandled exception closed the program. Keep the last valid layout instead.
            catch (InvalidOperationException) { }
            finally { applyingProgrammatically = false; }
        }
        void ApplySplitterRatioCore()
        {
            // Setting Panel1MinSize/Panel2MinSize before the control has real bounds throws
            // ("SplitterDistance must be between Panel1MinSize and Width - Panel2MinSize")
            // because SplitContainer validates SplitterDistance against them immediately - only
            // apply the minimums once Height is known, right before SplitterDistance.
            int availableForMinimums = Math.Max(0, split.Height - split.SplitterWidth);
            split.Panel1MinSize = Math.Min(canvasMinHeight, availableForMinimums);
            split.Panel2MinSize = Math.Min(bottomPanelMinHeight, Math.Max(0, availableForMinimums - split.Panel1MinSize));
            int desired = (int)Math.Round(split.Height * UserPreferences.BottomSplitterRatio);
            int min = split.Panel1MinSize;
            int max = Math.Max(min, split.Height - split.Panel2MinSize - split.SplitterWidth);
            split.SplitterDistance = Math.Clamp(desired, min, max);
        }
        // Re-apply the remembered ratio on every resize (window maximize, monitor change, etc.)
        // until the user actually drags the splitter themselves - a one-shot initial distance
        // would otherwise "stick" as an absolute pixel value and go stale (e.g. collapsing the
        // bottom panel again after maximizing from a smaller starting size).
        split.SizeChanged += (_, _) =>
        {
            if (!userAdjustedSplitter) ApplySplitterRatio();
        };
        split.SplitterMoving += (_, e) => dragging = !e.Cancel;
        split.SplitterMoved += (_, _) =>
        {
            if (applyingProgrammatically || split.Height <= 0) return;
            // SplitterMoved fires for ANY change to SplitterDistance, including the framework's own
            // re-anchoring while the container resizes. SplitterMoving fires only while the user moves
            // the bar. (The mouse button state is no test: it is also down during a title-bar drag or
            // a click in another program, and a bogus ratio was then saved.)
            if (!dragging) return;
            dragging = false;
            userAdjustedSplitter = true;
            UserPreferences.BottomSplitterRatio = (double)split.SplitterDistance / split.Height;
        };
        Panel drawingPanel = new() { Dock = DockStyle.Fill };
        Panel countPanel = new() { Dock = DockStyle.Bottom, Height = Math.Max(22, new Font("Segoe UI", 7.5f).Height + 6), BackColor = Color.FromArgb(222, 228, 234), Padding = new Padding(6, 0, 4, 0) };
        _holeCountStrip.Dock = DockStyle.Fill;
        _holeCountStrip.Font = new Font("Segoe UI", 7.5f);
        _holeCountStrip.TextAlign = ContentAlignment.MiddleLeft;
        _holeCountStrip.ForeColor = Color.FromArgb(45, 58, 68);
        _holeCountStrip.Text = "Hole counts: compute a design.";
        _holeCountStrip.AutoEllipsis = true;
        countPanel.Controls.Add(_holeCountStrip);
        // UI-31: the display toggles share the strip under the drawing. Floating over it, they covered the crown of
        // the tunnel on a small window.
        FlowLayoutPanel overlay = BuildCanvasOverlayControls();
        overlay.Dock = DockStyle.Right;
        _canvasOverlay = overlay;
        countPanel.Controls.Add(overlay);
        countPanel.Height = Math.Max(countPanel.Height, overlay.PreferredSize.Height);
        _reportPreview.Dock = DockStyle.Fill;
        _reportPreview.AllowWebBrowserDrop = false;
        _reportPreview.ScriptErrorsSuppressed = true;
        _reportPreview.Visible = false;
        drawingPanel.Controls.Add(_canvas);
        drawingPanel.Controls.Add(_reportPreview);
        drawingPanel.Controls.Add(countPanel);
        _outputPage.AttachModel(drawingPanel);
        split.Panel1.Controls.Add(_outputPage);

        _bottomTabs.Dock = DockStyle.Fill;
        _bottomTabs.TabPages.Clear();
        EngineeringTabs.Apply(_bottomTabs);
        _schedule.Dock = DockStyle.Fill;
        _schedule.ReadOnly = false;
        _schedule.AllowUserToAddRows = false;
        _schedule.RowHeadersVisible = false;
        _schedule.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _schedule.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _schedule.MultiSelect = false;
        EngineeringGrid.Apply(_schedule, readOnly: false);
        _schedule.CellBeginEdit += (_, _) => _pendingScheduleUndo = CaptureHoleStates();
        _schedule.CellEndEdit += (_, e) =>
        {
            List<HoleState>? before = _pendingScheduleUndo;
            _pendingScheduleUndo = null;
            if (ApplyScheduleEdit(e.RowIndex, e.ColumnIndex) && before is not null) CommitUndo(before);
        };
        _schedule.SelectionChanged += (_, _) => SelectHoleFromSchedule();
        _schedule.CellDoubleClick += (_, _) => EditSelectedHole();
        ConfigureReadOnlyGrid(_chargingGrid);
        ConfigureReadOnlyGrid(_blastParameterGrid);
        ConfigureReadOnlyGrid(_zoneOutputGrid);
        ConfigureReadOnlyGrid(_methodComparisonGrid);
        ConfigureReadOnlyGrid(_delayGrid);
        _delayGrid.SelectionChanged += (_, _) => HighlightSelectedDelay();
        _delayGrid.CurrentCellChanged += (_, _) => HighlightSelectedDelay();
        ConfigureReadOnlyGrid(_constructionGrid);
        ConfigureReadOnlyGrid(_warnings);
        AttachGridContextMenu(_schedule);
        AttachGridContextMenu(_blastParameterGrid);
        AttachGridContextMenu(_chargingGrid);
        AttachGridContextMenu(_delayGrid);
        AttachGridContextMenu(_methodComparisonGrid);
        AttachGridContextMenu(_warnings);
        // INF-22: double-click a warning row to open the phase that fixes it.
        _warnings.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= _warnings.Rows.Count) return;
            if (_warnings.Rows[e.RowIndex].Tag is WarningPhase phase && Enum.IsDefined(typeof(DesignPhase), (int)phase))
                SelectPhase((DesignPhase)(int)phase);
        };
        _bottomTabs.TabPages.Add(BuildScheduleTab("Drillhole Schedule", _schedule));
        _bottomTabs.TabPages.Add(BuildScheduleTab("Blast Parameters", _blastParameterGrid));
        _bottomTabs.TabPages.Add(BuildScheduleTab("Charging", _chargingGrid));
        _bottomTabs.TabPages.Add(BuildScheduleTab("Delays", _delayGrid));
        _summary.Dock = DockStyle.Fill;
        _bottomTabs.TabPages.Add(new TabPage("Method Trace") { Controls = { _summary } });
        _bottomTabs.TabPages.Add(_warningsTab = new TabPage("Warnings") { Controls = { _warnings } });
        _bottomTabs.TabPages.Add(BuildFieldResultsTab());
        BuildIntelligencePanel(); // keep intelligence logic initialised; not shown as a tab
        _bottomTabs.SelectedIndexChanged += (_, _) =>
        {
            string selected = _bottomTabs.SelectedTab?.Text ?? "";
            if (selected.Contains("Charging", StringComparison.OrdinalIgnoreCase)) SetCanvasView(CanvasViewMode.Charging);
            else if (selected.Contains("Delay", StringComparison.OrdinalIgnoreCase)) SetCanvasView(CanvasViewMode.Delay);
            else if (selected.Contains("Trace", StringComparison.OrdinalIgnoreCase)) SetCanvasView(CanvasViewMode.Pattern);
        };
        // One "Pop out" for the table in front, on the tab row: the separate button row cost a table row per tab.
        Button popOut = SmallActionButton("Pop out");
        popOut.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        popOut.Margin = Padding.Empty;
        _toolTip.SetToolTip(popOut, "Open this table in its own window");
        popOut.Click += (_, _) =>
        {
            if (TableInFront() is DataGridView grid) PopOutGrid(_bottomTabs.SelectedTab!.Text, grid);
        };
        _bottomTabs.SelectedIndexChanged += (_, _) => popOut.Visible = TableInFront() is not null;
        split.Panel2.Controls.Add(_bottomTabs);
        split.Panel2.Controls.Add(popOut);
        split.Panel2.Resize += (_, _) => popOut.Location = new Point(Math.Max(0, split.Panel2.ClientSize.Width - popOut.Width - 4), 1);
        popOut.BringToFront();
        EngineeringTabs.FitToWidth(_bottomTabs, () => popOut.Visible ? popOut.Width + 8 : 0);
        _outputPage.ExportPdfRequested += (_, _) => ExportOutputPagePdf();
        _outputPage.ExportDxfRequested += (_, _) => ExportDxf();
        _outputPage.PrintRequested += (_, _) => PrintRoundSheet();
        _outputPage.ExportGuard = EnsureDesignCurrentForExport;
        workspace.Controls.Add(split);
        return workspace;
    }

    private FlowLayoutPanel BuildCanvasOverlayControls()
    {
        // Only the most-used toggles sit directly on the strip; the rest (damage envelopes,
        // detonator-sheet-only options) collapse into a "More" dropdown so the row never has to
        // stretch past the drawing panel's width (it used to run off the right edge on anything
        // narrower than ~700px, leaving the last few toggles unreachable).
        FlowLayoutPanel panel = new()
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(4, 2, 4, 2),
            BackColor = Color.Transparent
        };

        // UI-31: the delay numerals start switched off on screen only (the Delay view and the sheets always show them);
        // together with the hole IDs they covered the pattern. The printed sheet uses its own canvas and options.
        panel.Controls.Add(OverlayCheck("IDs", CanvasDisplayOptions.HoleLabels, true));
        panel.Controls.Add(OverlayCheck("Delay", CanvasDisplayOptions.DetonatorLabels, false));
        panel.Controls.Add(OverlayCheck("Zones", CanvasDisplayOptions.ZoneLines, true));
        panel.Controls.Add(OverlayCheck("Rulers", CanvasDisplayOptions.Rulers, true));
        panel.Controls.Add(OverlayCheck("Grid", CanvasDisplayOptions.Grid, _canvas.HasDisplayOption(CanvasDisplayOptions.Grid)));

        ContextMenuStrip moreMenu = new();
        AddMoreOverlayOption(moreMenu, "Bottoms (hole toe/bottom positions)", CanvasDisplayOptions.HoleBottoms, false);
        AddMoreOverlayOption(moreMenu, "D-C (cut damage envelope)", CanvasDisplayOptions.DamageCut, false);
        AddMoreOverlayOption(moreMenu, "D-S (stoping damage envelope)", CanvasDisplayOptions.DamageProduction, false);
        AddMoreOverlayOption(moreMenu, "D-P (contour/perimeter damage envelope)", CanvasDisplayOptions.DamageContour, false);
        AddMoreOverlayOption(moreMenu, "D-Env (combined damage envelope)", CanvasDisplayOptions.DamageEnvelope, false);
        // Detonator Layout sheet only: mono B/W numbers instead of per-interval colour, and an
        // optional per-hole cartridge-count readout (off by default above a 25 m2 face - clutter).
        AddMoreOverlayOption(moreMenu, "Mono (monochrome delay numbers)", CanvasDisplayOptions.DelayMonochrome, false);
        AddMoreOverlayOption(moreMenu, "Pcs (cartridge count per hole)", CanvasDisplayOptions.CartridgeCount, false);
        moreMenu.Items[^1].Click += (_, _) => _cartridgeCountChosen = true; // from now on the face area no longer decides
        // UI-25: screen-only display of the Design View (print and exports always stay Light).
        moreMenu.Items.Add(new ToolStripSeparator());
        AddMoreOverlayOption(moreMenu, "Legend (symbols in use)", CanvasDisplayOptions.ScreenLegend, true);
        AddMoreOverlayOption(moreMenu, "Timing contours (Delay view)", CanvasDisplayOptions.TimingContours, false);
        ToolStripMenuItem darkTheme = new("Dark canvas theme") { CheckOnClick = true, Checked = _canvas.Theme == CanvasTheme.Dark };
        darkTheme.CheckedChanged += (_, _) => _canvas.Theme = darkTheme.Checked ? CanvasTheme.Dark : CanvasTheme.Light;
        moreMenu.Items.Add(darkTheme);

        Button more = new()
        {
            Text = "More ▾",
            AutoSize = true,
            Height = 20,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 7.5f),
            Margin = new Padding(6, 1, 2, 0),
            BackColor = Color.White,
            ForeColor = UiPalette.Accent
        };
        more.Click += (_, _) => moreMenu.Show(more, new Point(0, more.Height));
        Button fit = new()
        {
            Text = "Fit",
            AutoSize = true,
            Height = 20,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 7.5f),
            Margin = new Padding(6, 1, 2, 0),
            BackColor = Color.White,
            ForeColor = UiPalette.Accent
        };
        fit.Click += (_, _) => _canvas.ZoomToFit();
        _toolTip.SetToolTip(fit, "Zoom to fit (Ctrl+0)");
        panel.Controls.Add(fit);
        panel.Controls.Add(more);
        return panel;
    }

    private void AddMoreOverlayOption(ContextMenuStrip menu, string text, CanvasDisplayOptions option, bool initial)
    {
        ToolStripMenuItem item = new(text) { CheckOnClick = true, Checked = initial };
        _canvas.SetDisplayOption(option, initial);
        item.CheckedChanged += (_, _) => _canvas.SetDisplayOption(option, item.Checked);
        _canvas.DisplayOptionsChanged += (_, _) => item.Checked = _canvas.HasDisplayOption(option);
        menu.Items.Add(item);
    }

    private CheckBox OverlayCheck(string text, CanvasDisplayOptions option, bool initial)
    {
        CheckBox check = new()
        {
            Text = text,
            Checked = initial,
            AutoSize = true,
            Font = new Font("Segoe UI", 7.5f),
            Margin = new Padding(4, 1, 4, 0)
        };
        _canvas.SetDisplayOption(option, initial);
        check.CheckedChanged += (_, _) => _canvas.SetDisplayOption(option, check.Checked);
        _canvas.DisplayOptionsChanged += (_, _) => check.Checked = _canvas.HasDisplayOption(option);
        return check;
    }

    private static TabPage BuildScheduleTab(string title, DataGridView grid) =>
        new(title) { Padding = new Padding(3), Controls = { grid } };

    private DataGridView? TableInFront() =>
        _bottomTabs.SelectedTab?.Controls.OfType<DataGridView>().FirstOrDefault();

    private static Button SmallActionButton(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Height = 26,
        Margin = new Padding(4, 0, 0, 0),
        FlatStyle = FlatStyle.Flat,
        Font = new Font("Segoe UI", 7.5f),
        BackColor = Color.White,
        ForeColor = UiPalette.Accent
    };

    private void PopOutGrid(string title, DataGridView source)
    {
        Form window = new()
        {
            Text = $"{title} - {Branding.ProductName}",
            StartPosition = FormStartPosition.CenterParent,
            Width = 1100,
            Height = 650
        };
        DataGridView copy = new();
        EngineeringGrid.Apply(copy);
        copy.ReadOnly = true;
        foreach (DataGridViewColumn column in source.Columns)
        {
            DataGridViewColumn clone = (DataGridViewColumn)column.Clone();
            clone.Visible = column.Visible;
            clone.HeaderText = column.HeaderText;
            clone.FillWeight = column.FillWeight;
            copy.Columns.Add(clone);
        }
        foreach (DataGridViewRow row in source.Rows)
        {
            if (row.IsNewRow) continue;
            int index = copy.Rows.Add(row.Cells.Cast<DataGridViewCell>().Select(c => c.Value).ToArray());
            copy.Rows[index].DefaultCellStyle.Font = row.DefaultCellStyle.Font;
        }
        window.Controls.Add(copy);
        window.AutoScaleMode = AutoScaleMode.Dpi; // UI-58: scale the 1100x650 pop-out with the screen
        window.AutoScaleDimensions = new SizeF(96F, 96F);
        window.Show(this);
    }

    private static Label GridLabel(string text) => new()
    {
        Dock = DockStyle.Fill,
        Text = text,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(4, 0, 0, 0),
        Font = new Font("Segoe UI", 8f, FontStyle.Bold),
        ForeColor = Color.FromArgb(45, 58, 68),
        BackColor = Color.FromArgb(232, 236, 240)
    };

    // UI-58: column Name stays the code name (looked up elsewhere); HeaderText is the friendly label with units.
    private static readonly Dictionary<string, (string Header, bool Numeric)> FriendlyHeaders = new()
    {
        ["Group"] = ("Group", false), ["Holes"] = ("Holes", true), ["Drilling_m"] = ("Drilling (m)", true),
        ["Charge_kg"] = ("Charge (kg)", true), ["BottomCharge_kg"] = ("Bottom charge (kg)", true),
        ["ColumnCharge_kg"] = ("Column charge (kg)", true), ["BottomCart"] = ("Bottom cartridges", true),
        ["ColumnCart"] = ("Column cartridges", true), ["Avg_kg_per_hole"] = ("Average per hole (kg)", true),
        ["Stem_m"] = ("Stemming (m)", true), ["Remarks"] = ("Remarks", false),
        ["Zone"] = ("Zone", false), ["Subsection"] = ("Subsection", false), ["Burden_m"] = ("Burden (m)", true),
        ["Spacing_m"] = ("Spacing (m)", true), ["Rows"] = ("Rows", true), ["DrillingLength_m"] = ("Drilling length (m)", true),
        ["Explosive"] = ("Explosive", false), ["CartridgeDia_mm"] = ("Cartridge dia (mm)", true),
        ["CartridgesPerHole"] = ("Cartridges per hole", true), ["ChargePerHole_kg"] = ("Charge per hole (kg)", true),
        ["BottomChargePerHole_kg"] = ("Bottom charge per hole (kg)", true), ["ColumnChargePerHole_kg"] = ("Column charge per hole (kg)", true),
        ["Notes"] = ("Notes", false),
        ["Use"] = ("Use", false), ["Method"] = ("Method", false), ["Supported_Cuts"] = ("Supported cuts", false),
        ["Cut_Used"] = ("Cut used", false), ["Explosive_kg"] = ("Explosive (kg)", true),
        ["SpecificCharge_kg_m3"] = ("Specific charge (kg/m³)", true), ["SpecificDrilling_m_m3"] = ("Specific drilling (m/m³)", true),
        ["MaxDelayCharge_kg"] = ("Max charge per delay (kg)", true), ["PPV_mm_s"] = ("PPV (mm/s)", true),
        ["Warnings"] = ("Warnings", false), ["Status"] = ("Status", false),
        ["Seq"] = ("Seq.", true), ["Delay"] = ("Delay #", true), ["Time_ms"] = ("Time (ms)", true), ["Interval_ms"] = ("Interval (ms)", true),
        ["Detonator"] = ("Detonator", false), ["Hole_Count"] = ("Holes", true), ["Groups"] = ("Groups", false),
        ["Hole_IDs"] = ("Hole IDs", false), ["Max_Charge_OK"] = ("Max charge OK", false), ["PPV_OK"] = ("PPV OK", false),
        ["Sequence_Check"] = ("Sequence check", false), ["Action"] = ("Action", false),
        ["No"] = ("No.", true), ["Type"] = ("Type", false), ["Geometry_m"] = ("Geometry (m)", false),
        ["Length_or_Radius_m"] = ("Length / radius (m)", true)
    };

    private static void ApplyFriendlyHeaders(DataGridView grid)
    {
        foreach (DataGridViewColumn column in grid.Columns)
        {
            if (!FriendlyHeaders.TryGetValue(column.Name, out (string Header, bool Numeric) map)) continue;
            column.HeaderText = map.Header;
            DataGridViewContentAlignment align = map.Numeric ? DataGridViewContentAlignment.MiddleRight : DataGridViewContentAlignment.MiddleLeft;
            column.HeaderCell.Style.Alignment = align;
            column.DefaultCellStyle.Alignment = align;
        }
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True; // wrap instead of clipping at high DPI
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
    }

    private static void ConfigureReadOnlyGrid(DataGridView grid)
    {
        EngineeringGrid.Apply(grid);
    }

    private void AttachGridContextMenu(DataGridView grid)
    {
        ContextMenuStrip ctx = new();
        ctx.Items.Add("Copy row", null, (_, _) => CopyGridRowToClipboard(grid));
        ctx.Items.Add("Copy table (paste into Excel)", null, (_, _) => CopyGridToClipboard(grid));
        grid.ContextMenuStrip = ctx;
    }

    /// <summary>The visible columns, in display order, with their headers.</summary>
    private void CopyGridToClipboard(DataGridView grid)
    {
        DataGridViewColumn[] columns = grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).OrderBy(c => c.DisplayIndex).ToArray();
        if (columns.Length == 0) return;
        static string Clean(string? text) => (text ?? "").Replace('\t', ' ').Replace("\r", "").Replace('\n', ' ');
        IEnumerable<string> lines = grid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow)
            .Select(r => string.Join('\t', columns.Select(c => Clean(r.Cells[c.Index].FormattedValue?.ToString()))));
        Clipboard.SetText(WithTableTrailer(string.Join(Environment.NewLine, lines.Prepend(string.Join('\t', columns.Select(c => Clean(c.HeaderText)))))));
    }

    private static void CopyGridRowToClipboard(DataGridView grid)
    {
        if (grid.CurrentRow is not DataGridViewRow row) return;
        var parts = row.Cells.Cast<DataGridViewCell>()
                       .Select(c => c.FormattedValue?.ToString() ?? "");
        Clipboard.SetText(string.Join("\t", parts));
    }


    private Control BuildIntelligencePanel()
    {
        SplitContainer split = new()
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterDistance = 170
        };
        split.Panel1.Controls.Add(_learningDashboard);

        SplitContainer lower = new()
        {
            Dock = DockStyle.Fill,
            SplitterDistance = 440
        };
        _intelligence.Dock = DockStyle.Fill;
        lower.Panel1.Controls.Add(_intelligence);

        TabControl reviewTabs = new() { Dock = DockStyle.Fill };
        Panel suggestionPanel = new() { Dock = DockStyle.Fill };
        FlowLayoutPanel actions = new() { Dock = DockStyle.Top, Height = 32, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        Button approve = new() { Text = "Approve", Width = 76 };
        Button reject = new() { Text = "Reject", Width = 70 };
        Button defer = new() { Text = "Defer", Width = 70 };
        Button export = new() { Text = "Export Anonymized Data", Width = 150 };
        approve.Click += (_, _) => SetSelectedCalibrationStatus(ApprovalStatus.Approved);
        reject.Click += (_, _) => SetSelectedCalibrationStatus(ApprovalStatus.Rejected);
        defer.Click += (_, _) => SetSelectedCalibrationStatus(ApprovalStatus.Deferred);
        export.Click += (_, _) => ExportLearningDataset();
        actions.Controls.AddRange(new Control[] { approve, reject, defer, export });

        _calibrationGrid.Dock = DockStyle.Fill;
        _calibrationGrid.ReadOnly = true;
        _calibrationGrid.AllowUserToAddRows = false;
        _calibrationGrid.RowHeadersVisible = false;
        _calibrationGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _calibrationGrid.MultiSelect = false;
        _calibrationGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        suggestionPanel.Controls.Add(_calibrationGrid);
        suggestionPanel.Controls.Add(actions);

        Panel qualityPanel = new() { Dock = DockStyle.Fill };
        FlowLayoutPanel qualityActions = new() { Dock = DockStyle.Top, Height = 32, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        Button exportQuality = new() { Text = "Export Quality CSV", Width = 130 };
        exportQuality.Click += (_, _) => ExportLearningQualityCsv();
        qualityActions.Controls.Add(exportQuality);
        ConfigureReadOnlyGrid(_learningQualityGrid);
        qualityPanel.Controls.Add(_learningQualityGrid);
        qualityPanel.Controls.Add(qualityActions);

        reviewTabs.TabPages.Add(new TabPage("Calibration Suggestions") { Controls = { suggestionPanel } });
        reviewTabs.TabPages.Add(new TabPage("Learning Quality") { Controls = { qualityPanel } });
        lower.Panel2.Controls.Add(reviewTabs);
        split.Panel2.Controls.Add(lower);
        return split;
    }


    private async void NewProject() =>
        await RunCommandAsync("New Project", async () =>
        {
            if (!await ConfirmContinueWithUnsavedChanges().ConfigureAwait(true)) return;
            ApplyNewProject();
            await ShowStartPageAsync().ConfigureAwait(true);
        }).ConfigureAwait(true);

    private void ApplyNewProject()
    {
        _suppressDirty = true;
        _input = CreateNewProjectInput();
        _projectSettings = new ProjectSettings();
        _design = null;
        _designSnapshots = [];
        _designStale = false;
        _outputPage.SetStale(false);
        DetachProjectFile();
        _fieldResults.Clear();
        _calibrationSuggestions.Clear();
        _explosiveProducts.Clear();
        _explosiveProducts.AddRange(StartupProducts());
        _nepalRockUnits.Clear();
        _nepalRockUnits.AddRange(StartupRockUnits());
        RefreshExplosiveLibrary();
        RefreshNepalRockList();
        ApplyInputToFields(_input);
        _canvas.LoadDesign(null);
        UpdateHoleCountStrip();
        _canvas.LoadSection(_input, zoomToFit: true);
        ClearDesignTables();
        _estimate.Items.Add("Compute a design to display explosive and drilling estimates.");
        _calibrationGrid.Columns.Clear();
        _learningDashboard.LoadRecords([]);
        _reportPreview.DocumentText = "";
        _canvas.LoadConstructionEntities([]);
        FillConstructionSchedule();
        _selectedHole = null;
        _addHoleButton.Enabled = false;
        _editHoleButton.Enabled = false;
        _deleteHoleButton.Enabled = false;
        ClearUndoRedo();
        FillIntelligence();
        RefreshFieldResults();
        UpdateModelTree();
        _suppressDirty = false;
        _isDirty = false;
        RefreshComputeState();
        _statusText.Text = "New project";
    }

    /// <summary>
    /// Loads the demo defaults and computes immediately - used by <c>--demo</c> at startup
    /// (see Program.cs) so scripts/ui_snapshot.ps1 can capture an "after compute" screenshot
    /// without driving the UI.
    /// </summary>
    internal void LoadDemoDefaultsAndCompute()
    {
        // Start-up / smoke helper: nothing of the user's is open yet, so no unsaved-changes prompt.
        ApplyDemoDefaults();
        Compute();
    }

    private async void LoadDemoDefaults() =>
        await RunCommandAsync("Load Demo Defaults", async () =>
        {
            if (await ConfirmContinueWithUnsavedChanges().ConfigureAwait(true)) ApplyDemoDefaults();
        }).ConfigureAwait(true);

    private void ApplyDemoDefaults()
    {
        _suppressDirty = true;
        // The demo is a round of its own: Save must not write it over the project that was open.
        DetachProjectFile();
        _input = CreateDemoReadyInput();
        _design = null;
        _designSnapshots = [];
        _designStale = false;
        _outputPage.SetStale(false);
        ApplyInputToFields(_input);
        _canvas.LoadDesign(null);
        UpdateHoleCountStrip();
        _canvas.LoadSection(_input, zoomToFit: true);
        ClearDesignTables();
        _estimate.Items.Add("Demo defaults loaded. Press Compute to generate the blast design.");
        _selectedHole = null;
        _addHoleButton.Enabled = false;
        _editHoleButton.Enabled = false;
        _deleteHoleButton.Enabled = false;
        ClearUndoRedo();
        UpdateModelTree();
        _suppressDirty = false;
        _isDirty = false;
        RefreshComputeState();
        _statusText.Text = "Demo defaults loaded. Compute is ready.";
    }

    internal static DesignInput CreateDemoReadyInput() => new()
    {
        SectionDefinitionConfirmed = true,
        RockMassQualityConfirmed = true,
        DrillingDetailsConfirmed = true,
        ExplosiveDetailsConfirmed = true,
        FiringDetailsConfirmed = true,
        ProjectName = "Demo Hydropower Project",
        TunnelName = "Headrace Tunnel Adit",
        Chainage = "CH 0+000",
        DrawingNo = "NBD-DEMO-001",
        Revision = "A",
        PreparedBy = "Design Engineer",
        CheckedBy = "Review Engineer",
        ApprovedBy = "Chief Engineer",
        GeometryType = GeometryType.HorseshoeTunnel,
        Width = 6.2,
        Height = 5.8,
        ArchRadius = 3.2,
        SidewallHeight = 2.45,
        InvertDish = 0.35,
        FlatInvert = false,
        Advance = 3.0,
        OverbreakAllowance = 0.10,
        RockType = RockType.Gneiss,
        WeatheringGrade = WeatheringGrade.SlightlyWeathered,
        UCS = 80,
        RMR = 55,
        QValue = 4,
        RockMassQualityClass = 3,
        RockMassQualityBasis = RockBasis.Direct, // ENG-28: new-round default is an explicit Class III choice
        RQD = 65,
        Jn = 6,
        Jr = 2,
        Ja = 2,
        Jw = 1,
        SRF = 2.5,
        ProtodyakonovF = 8,
        JointSpacing = 0.7,
        Groundwater = GroundwaterCondition.Damp,
        DrillingEquipment = DrillingEquipment.BoomJumbo,
        BlastDesignMethod = BlastDesignMethod.NepalAdaptive,
        HoleDiameter = 45,
        EmptyHoleDiameter = 102,
        MaxPracticalDepth = 4.5,
        DrillingAccuracyPercent = 2.5,
        LookoutAngle = 2,
        BoundaryClearanceM = 0.4,
        StemLength = 0.8,
        DetonatorSystem = DetonatorSystem.NonElectric,
        DelayInterval = 25,
        MaxChargePerDelay = 25,
        VibrationDistance = 100,
        PpvSiteConstantK = 700,
        PpvAttenuationAlpha = 1.6,
        PpvLimit = 25,
        CutMethod = CutMethod.Auto,
        ExplosiveSnapshot = new ExplosiveProduct
        {
            Manufacturer = "Demo Manufacturer",
            ProductName = "Cartridge Emulsion 32 mm",
            ExplosiveType = ExplosiveType.CartridgeEmulsion,
            Density = 1150,
            CartridgeDiameter = 32,
            CartridgeLength = 250,
            CartridgeMass = 0.25,
            VOD = 4500,
            SpecificEnergy = 3.2,
            WaterResistance = WaterResistance.Good,
            WetHoleSuitable = true,
            UndergroundSuitable = true,
            VerificationStatus = VerificationStatus.UserDefined,
            DatasheetReference = "Demo values for software checking"
        }
    };

    internal static DesignInput CreateNewProjectInput()
    {
        DesignInput input = CreateDemoReadyInput();
        input.ProjectName = "Nepal Hydropower Project";
        input.TunnelName = "Tunnel 1";
        input.DrawingNo = "BD-001";
        input.PreparedBy = "";
        input.CheckedBy = "";
        input.ApprovedBy = "";
        input.SectionDefinitionConfirmed = false;
        input.RockMassQualityConfirmed = false;
        input.DrillingDetailsConfirmed = false;
        input.ExplosiveDetailsConfirmed = false;
        input.FiringDetailsConfirmed = false;
        input.RockMassQualityClass = 0;
        input.QValue = 0;
        input.RMR = 0;
        return input;
    }

    internal static bool UnattendedMode { get; set; }
    private bool _closeConfirmed;
    private bool _closePromptOpen;

    private void ApplyInputToFields(DesignInput input)
    {
        RefreshDesignBasis();
    }

    private void SetText(string key, object value)
    {
        if (_fields.TryGetValue(key, out Control? c) && c is TextBox box)
        {
            box.Text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }
    }

    private void SetEnum<T>(string key, T value) where T : struct, Enum
    {
        if (_fields.TryGetValue(key, out Control? c) && c is ComboBox combo) combo.SelectedItem = value;
    }

    private void SetBool(string key, bool value)
    {
        if (_fields.TryGetValue(key, out Control? c) && c is CheckBox check) check.Checked = value;
    }

    private void OpenProjectSettings()
    {
        using ProjectSettingsForm form = new(_projectSettings, _input);
        if (form.ShowDialog(this) != DialogResult.OK) return;

        string before = InputFingerprint(_input);
        _projectSettings = form.Settings;
        ApplyApprovalRule();
        DesignInput projectInput = form.Input;
        _input.ProjectName = projectInput.ProjectName;
        _input.TunnelName = projectInput.TunnelName;
        _input.Chainage = projectInput.Chainage;
        _input.DrawingNo = projectInput.DrawingNo;
        _input.Revision = projectInput.Revision;
        _input.DesignDate = projectInput.DesignDate;
        _input.PreparedBy = projectInput.PreparedBy;
        _input.CheckedBy = projectInput.CheckedBy;
        _input.ApprovedBy = projectInput.ApprovedBy;
        _input.OriginX          = _projectSettings.DefaultOriginX;
        _input.OriginY          = _projectSettings.DefaultOriginY;
        _input.OriginZ          = _projectSettings.DefaultOriginZ;
        _input.AzimuthDegrees   = _projectSettings.DefaultAzimuthDegrees;
        _input.GradientPercent  = _projectSettings.DefaultGradientPercent;
        _input.CutMethod        = _projectSettings.DefaultCutMethod;
        _input.BlastDesignMethod = _projectSettings.DefaultBlastDesignMethod;
        _input.DetonatorSystem  = _projectSettings.DefaultDetonatorSystem;
        _input.MaxChargePerDelay = _projectSettings.DefaultMaxChargePerDelay;
        _input.PpvSiteConstantK = _projectSettings.DefaultPpvSiteConstantK;
        _input.PpvAttenuationAlpha = _projectSettings.DefaultPpvAttenuationAlpha;
        _input.VibrationDistance = _projectSettings.DefaultVibrationDistance;
        _input.PpvLimit         = _projectSettings.DefaultPpvLimit;
        ApplyInputToFields(_input);
        MarkInputChanged(before, $"Project settings updated | Method: {BlastDesignMethodCatalog.Get(_projectSettings.DefaultBlastDesignMethod).DisplayName}");
    }

    private void OpenProjectInformationDialog()
    {
        using ProjectInformationDialog dialog = new(_input);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        string before = InputFingerprint(_input);
        DesignInput result = dialog.Result;
        _input.ProjectName     = result.ProjectName;
        _input.TunnelName      = result.TunnelName;
        _input.Chainage        = result.Chainage;
        _input.ChainageMeters  = result.ChainageMeters;
        _input.DrawingNo       = result.DrawingNo;
        _input.Revision        = result.Revision;
        _input.PreparedBy      = result.PreparedBy;
        _input.CheckedBy       = result.CheckedBy;
        _input.ApprovedBy      = result.ApprovedBy;
        _input.OriginX         = result.OriginX;
        _input.OriginY         = result.OriginY;
        _input.OriginZ         = result.OriginZ;
        _input.AzimuthDegrees  = result.AzimuthDegrees;
        _input.GradientPercent = result.GradientPercent;
        _input.BlastDesignMethod = result.BlastDesignMethod;
        _input.CutMethod         = result.CutMethod;
        _projectSettings.DefaultBlastDesignMethod = result.BlastDesignMethod;
        _projectSettings.DefaultCutMethod         = result.CutMethod;
        MarkInputChanged(before, $"Project setup updated. Method: {BlastDesignMethodCatalog.Get(result.BlastDesignMethod).DisplayName}; cut option: {BlastDesignMethodCatalog.DisplayCut(result.CutMethod)}.");
    }

    private void OpenDesignWorkflow()
    {
        using DesignWorkflowDialog dialog = new(BuildDesignWorkflowSteps(), Compute, CanComputeFromFields);
        dialog.ShowDialog(this);
        RefreshComputeState();
    }

    private IReadOnlyList<DesignWorkflowStepDefinition> BuildDesignWorkflowSteps() =>
    [
        new("Project Settings",
            "Enter the project, tunnel, chainage, drawing, coordinate basis, blast design method, and cut method option. This is the first input parameter block.",
            OpenProjectInformationDialog,
            () => HasText("ProjectName") && HasText("TunnelName") && HasText("Chainage") ? DesignWorkflowStepStatus.Complete : DesignWorkflowStepStatus.Missing,
            () => MissingItems(
                (!HasText("ProjectName"), "Project name is required."),
                (!HasText("TunnelName"), "Tunnel or shaft name is required."),
                (!HasText("Chainage"), "Chainage label is required.")),
            "Project"),
        new("Tunnel Geometry",
            "Choose the standard tunnel or shaft section and enter width, height, advance and section parameters. The section is displayed on the CAD canvas before blast design is computed.",
            OpenTunnelSectionWizard,
            () => HasPositive("Width") && HasPositive("Height") && HasPositive("Advance") ? DesignWorkflowStepStatus.Complete : DesignWorkflowStepStatus.Missing,
            () => MissingItems(
                (!HasPositive("Width"), "Tunnel width or diameter must be greater than zero."),
                (!HasPositive("Height"), "Tunnel height must be greater than zero."),
                (!HasPositive("Advance"), "Round advance must be greater than zero.")),
            "Geometry"),
        new("Geology Model",
            "Enter rock type, UCS, RMR, Q, discontinuities, groundwater and Nepal Himalayan rock-mass basis. These values document the design basis and drive warnings/calibration checks.",
            OpenGeologyModelDialog,
            () => HasPositive("UCS") || HasPositive("RMR") || HasPositive("QValue") ? DesignWorkflowStepStatus.Complete : DesignWorkflowStepStatus.Missing,
            () => MissingItems(
                (!(HasPositive("UCS") || HasPositive("RMR") || HasPositive("QValue")), "Enter at least one of UCS, RMR, or Q-value.")),
            "Geology"),
        new("Drilling and Explosives",
            "Enter drilling equipment, hole diameters, explosive product, charging basis, detonator system, delay interval and vibration limits from one input hub.",
            OpenDrillingExplosiveWorkflow,
            () => HasPositive("HoleDiameter") && HasPositive("EmptyHoleDiameter") && HasPositive("Density") && HasPositive("CartridgeDiameter") && HasText("ProductName") ? DesignWorkflowStepStatus.Complete : DesignWorkflowStepStatus.Missing,
            () => MissingItems(
                (!HasPositive("HoleDiameter"), "Blast-hole diameter must be greater than zero."),
                (!HasPositive("EmptyHoleDiameter"), "Empty/relief-hole diameter must be greater than zero."),
                (!HasText("ProductName"), "Explosive product name is required."),
                (!HasPositive("Density"), "Explosive density must be greater than zero."),
                (!HasPositive("CartridgeDiameter"), "Cartridge diameter must be greater than zero.")),
            "Drill + Explosive"),
        new("Compute",
            "Compute the blast pattern after the required inputs are complete. The CAD view, grouped schedules, warnings, method trace and reports are updated after compute.",
            Compute,
            () => _design is not null ? DesignWorkflowStepStatus.Computed : CanComputeFromFields() ? DesignWorkflowStepStatus.Complete : DesignWorkflowStepStatus.Missing,
            () => ComputeMissingItems(),
            "Compute"),
        new("Results / Export",
            "Review drillhole schedule, charging schedule, delay sequence, warnings, report preview, DXF, CSV and HTML/PDF output. This is the output block.",
            () => SelectBottomTab("Summary"),
            () => _design is not null ? DesignWorkflowStepStatus.Complete : DesignWorkflowStepStatus.Missing,
            () => MissingItems((_design is null, "Compute a blast design before reviewing results or exporting drawings.")),
            "Results")
    ];

    private static IReadOnlyList<string> MissingItems(params (bool IsMissing, string Message)[] checks) =>
        checks.Where(c => c.IsMissing).Select(c => c.Message).ToList();

    private IReadOnlyList<string> ComputeMissingItems()
    {
        DesignInput input = _input;
        List<string> missing = [];
        if (!input.SectionDefinitionConfirmed) missing.Add("Define: Section.");
        if (!input.RockMassQualityConfirmed || !BlastabilityMapper.HasRockInput(input)) missing.Add("Define: Rock Mass Quality.");
        if (!input.DrillingDetailsConfirmed) missing.Add("Define: Drilling Details.");
        if (!input.ExplosiveDetailsConfirmed) missing.Add("Define: Explosive Details.");
        if (!input.FiringDetailsConfirmed) missing.Add("Define: Firing.");
        ValidationResult validation = DesignEngine.Validate(input);
        missing.AddRange(validation.Errors);
        missing = missing.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (missing.Count == 0 && _design is null) missing.Add("All required inputs are present. Click Compute.");
        return missing;
    }

    private void ShowRequiredInputWorkflowPrompt(ValidationResult validation)
    {
        string details = validation.Errors.Count > 0
            ? string.Join(Environment.NewLine, validation.Errors.Select(e => "- " + e))
            : string.Join(Environment.NewLine, ComputeMissingItems().Select(e => "- " + e));

        // INF-31: no modal dialog in an unattended run - it would wait forever for a click nobody makes.
        if (UnattendedMode)
            throw new InvalidOperationException("Compute refused the input (unattended run):" + Environment.NewLine + details);

        DialogResult answer = MessageBox.Show(
            this,
            "The design is not ready to compute.\n\n" +
            details +
            "\n\nOpen the next required workflow dialog now?",
            "Complete Required Inputs",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);

        if (answer == DialogResult.Yes)
        {
            OpenNextMissingWorkflowStep();
        }
    }

    private void OpenNextMissingWorkflowStep()
    {
        foreach (DesignWorkflowStepDefinition step in BuildDesignWorkflowSteps().Take(4))
        {
            if (step.StatusProvider() == DesignWorkflowStepStatus.Missing)
            {
                step.EditAction();
                return;
            }
        }

        OpenDesignWorkflow();
    }

    private bool CanComputeFromFields()
    {
        DesignInput input = _input;
        return input.SectionDefinitionConfirmed
            && input.RockMassQualityConfirmed
            && input.DrillingDetailsConfirmed
            && input.ExplosiveDetailsConfirmed
            && input.FiringDetailsConfirmed
            && BlastabilityMapper.HasRockInput(input)
            && input.Width > 0
            && input.Height > 0
            && input.Advance > 0
            && input.HoleDiameter > 0
            && input.ExplosiveSnapshot is { Density: > 0, CartridgeDiameter: > 0 }
            && !string.IsNullOrWhiteSpace(input.ExplosiveSnapshot.ProductName)
            && DesignEngine.Validate(input).IsValid;
    }

    private bool HasText(string key) => key switch
    {
        "ProjectName" => !string.IsNullOrWhiteSpace(_input.ProjectName),
        "TunnelName"  => !string.IsNullOrWhiteSpace(_input.TunnelName),
        "Chainage"    => !string.IsNullOrWhiteSpace(_input.Chainage),
        "ProductName" => !string.IsNullOrWhiteSpace(_input.ExplosiveSnapshot.ProductName),
        _             => _fields.TryGetValue(key, out Control? c) && c is TextBox b && !string.IsNullOrWhiteSpace(b.Text),
    };

    private bool HasPositive(string key) => key switch
    {
        "Width"             => _input.Width > 0,
        "Height"            => _input.Height > 0,
        "Advance"           => _input.Advance > 0,
        "UCS"               => _input.UCS > 0,
        "RMR"               => _input.RMR > 0,
        "QValue"            => _input.QValue > 0,
        "HoleDiameter"      => _input.HoleDiameter > 0,
        "EmptyHoleDiameter" => _input.EmptyHoleDiameter > 0,
        "Density"           => _input.ExplosiveSnapshot.Density > 0,
        "CartridgeDiameter" => _input.ExplosiveSnapshot.CartridgeDiameter > 0,
        _                   => _fields.TryGetValue(key, out Control? c) && c is TextBox b &&
                               double.TryParse(b.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0,
    };

    private void OpenGeologyModelDialog()
    {
        _input = ReadInput();
        using GeologyModelDialog dialog = new(_input);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        ApplyGeologyModelResult(dialog.Result);
    }

    private void ApplyGeologyModelResult(DesignInput result)
    {
        string before = InputFingerprint(_input);
        _input = result;
        ApplyInputToFields(_input);
        MarkInputChanged(before, "Geology model updated. Recompute the blast design to apply structural corrections.");
    }

    private void OpenDrillingEquipmentDialog()
    {
        _input = ReadInput();
        using DrillingEquipmentDialog dialog = new(_input);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        DesignInput result = dialog.Result;
        _input.DrillRigId            = result.DrillRigId;
        _input.DrillingEquipment     = result.DrillingEquipment;
        _input.HoleDiameter          = result.HoleDiameter;
        _input.EmptyHoleDiameter     = result.EmptyHoleDiameter;
        _input.EmptyHoleCount        = result.EmptyHoleCount;
        _input.MaxPracticalDepth     = result.MaxPracticalDepth;
        _input.Advance               = result.Advance;
        _input.BoundaryClearanceM    = result.BoundaryClearanceM;
        _input.DrillingAccuracyPercent = result.DrillingAccuracyPercent;
        _input.CollaringErrorM       = result.CollaringErrorM;
        _input.AngularDeviationMPerM = result.AngularDeviationMPerM;
        _input.LookoutAngle          = result.LookoutAngle;
        _input.OverbreakAllowance    = result.OverbreakAllowance;
        _input.CutMethod             = result.CutMethod;
        _input.VCutAngleAxisDeg      = result.VCutAngleAxisDeg;
        _input.VCutStyle             = result.VCutStyle;
        _input.ContourChargingMode   = result.ContourChargingMode;
        _input.SkillLevel            = result.SkillLevel;
        _input.ContourQuality        = result.ContourQuality;
        _input.DrillingDetailsConfirmed = true;
        ApplyInputToFields(_input);
        MarkDesignStale("Drilling details confirmed.");
        RefreshSectionPreview();
    }

    private void OpenDrillingExplosiveWorkflow()
    {
        using DrillingExplosiveWorkflowDialog dialog = new(
            OpenDrillingEquipmentDialog,
            OpenExplosiveProductDialog,
            OpenChargingModelDialog,
            OpenDetonatorDelayDialog,
            DrillingExplosiveStatusText);
        dialog.ShowDialog(this);
        RefreshComputeState();
    }

    private string DrillingExplosiveStatusText()
    {
        return
            $"Drilling equipment: {_input.DrillingEquipment}{(DrillRigCatalog.Find(_input.DrillRigId) is DrillRigEntry rig ? $" ({rig.DisplayName})" : "")}\r\n" +
            $"Hole / empty hole diameter: {_input.HoleDiameter:F0} / {_input.EmptyHoleDiameter:F0} mm\r\n" +
            $"Explosive: {_input.ExplosiveSnapshot.Manufacturer} {_input.ExplosiveSnapshot.ProductName} [{ProductStatus.Label(_input.ExplosiveSnapshot.VerificationStatus)}]\r\n" +
            $"Cartridge diameter / density: {_input.ExplosiveSnapshot.CartridgeDiameter:F0} mm / {_input.ExplosiveSnapshot.Density:F0} kg/m³\r\n" +
            // UI-33: no stem here - the engine sets each hole's stem from the method rules, and the
            // stored StemLength is only the default for a hand-added hole.
            $"Charge multipliers cut/stoping/contour/lifter: {_input.CutChargeMultiplier:F2}/{_input.StopingChargeMultiplier:F2}/{_input.ContourChargeMultiplier:F2}/{_input.LifterChargeMultiplier:F2}\r\n" +
            $"Firing: {_input.DetonatorSystem}, max charge/delay {_input.MaxChargePerDelay:F2} kg; " +
            (DetonatorSeriesCatalog.IsDefaultPlan(_input) ? "best delays chosen by the program"
                : _input.UseSiteDelayStock ? "site delay stock" : $"series {DetonatorSeriesCatalog.ResolveShortDelay(_input).Id} / {DetonatorSeriesCatalog.ResolveLongPeriod(_input).Id}");
    }

    private void OpenExplosiveProductDialog()
    {
        _input = ReadInput();
        using ExplosiveProductDialog dialog = new(_input.ExplosiveSnapshot, MergeExplosiveProducts([.. _explosiveProducts, ReadCurrentExplosiveProduct()])) { HoleDiameterMm = _input.HoleDiameter };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        ExplosiveProduct product = dialog.Result;
        StoreInUserLibrary([product]); // DAT-6: entered once, available in every project
        List<ExplosiveProduct> mergedProducts = MergeExplosiveProducts([.. _explosiveProducts, product, .. StartupProducts()]);
        _explosiveProducts.Clear();
        _explosiveProducts.AddRange(mergedProducts);
        RefreshExplosiveLibrary();
        _input.ExplosiveSnapshot = product;
        _input.ExplosiveDetailsConfirmed = true;
        ApplyInputToFields(_input);
        MarkDesignStale($"Explosive product confirmed: {product}.");
    }

    private void OpenDetonatorDelayDialog()
    {
        _input = ReadInput();
        using DetonatorDelayDialog dialog = new(_input);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        DesignInput result = dialog.Result;
        _input.DetonatorSystem   = result.DetonatorSystem;
        _input.DelayInterval     = result.DelayInterval;
        _input.MaxChargePerDelay = result.MaxChargePerDelay;
        _input.CutIntervalMs     = result.CutIntervalMs;
        _input.VibrationDistance = result.VibrationDistance;
        _input.PpvSiteConstantK  = result.PpvSiteConstantK;
        _input.PpvAttenuationAlpha = result.PpvAttenuationAlpha;
        _input.PpvLimit          = result.PpvLimit;
        _input.DamageCriticalPpvMms = result.DamageCriticalPpvMms;
        _input.DamagePpvConstantK = result.DamagePpvConstantK;
        _input.DamagePpvExponentA = result.DamagePpvExponentA;
        _input.DamagePpvExponentB = result.DamagePpvExponentB;
        _input.MuckingOversizeLimitM = result.MuckingOversizeLimitM;
        _input.MsDetonatorSeriesId = result.MsDetonatorSeriesId;
        _input.LpDetonatorSeriesId = result.LpDetonatorSeriesId;
        _input.CustomMsSeriesDefinition = result.CustomMsSeriesDefinition;
        _input.CustomLpSeriesDefinition = result.CustomLpSeriesDefinition;
        _input.UseSiteDelayStock = result.UseSiteDelayStock;
        _input.SiteStockMsNumbers = result.SiteStockMsNumbers;
        _input.SiteStockLpNumbers = result.SiteStockLpNumbers;
        _input.FiringDetailsConfirmed = true;
        ApplyInputToFields(_input);
        MarkDesignStale("Firing and vibration details confirmed.");
    }

    private void OpenChargingModelDialog()
    {
        _input = ReadInput();
        using ChargingModelDialog dialog = new(_input, MergeExplosiveProducts([.. _explosiveProducts, ReadCurrentExplosiveProduct()])) { Design = _design };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        string before = InputFingerprint(_input);
        DesignInput result = dialog.Result;
        _input.Advance = result.Advance;
        _input.HoleDiameter = result.HoleDiameter;
        _input.CouplingRatio = result.CouplingRatio;
        _input.StemLength = result.StemLength;
        _input.CutChargeMultiplier = result.CutChargeMultiplier;
        _input.StopingChargeMultiplier = result.StopingChargeMultiplier;
        _input.ContourChargeMultiplier = result.ContourChargeMultiplier;
        _input.LifterChargeMultiplier = result.LifterChargeMultiplier;
        _input.ExplosiveSnapshot.CartridgeDiameter = result.ExplosiveSnapshot.CartridgeDiameter;
        _input.ZoneChargingPlan = result.ZoneChargingPlan;
        ApplyInputToFields(_input);
        MarkInputChanged(before, "Charging model updated. Recompute to update charge quantities and vibration checks.");
    }

    private void OpenTunnelSectionWizard()
    {
        DesignInput current = ReadInput();
        using TunnelSectionWizardForm wizard = new(current);
        if (wizard.ShowDialog(this) != DialogResult.OK) return;

        DesignInput section = wizard.Result;
        current.GeometryType = section.GeometryType;
        current.Width = section.Width;
        current.Height = section.Height;
        current.ArchRadius = section.ArchRadius;
        current.SidewallHeight = section.SidewallHeight;
        current.InvertDish = section.InvertDish;
        current.SidewallRadius = section.SidewallRadius;
        current.FlatInvert = section.FlatInvert;
        current.Advance = section.Advance;
        current.OverbreakAllowance = section.OverbreakAllowance;
        current.SectionDefinitionConfirmed = true;
        _input = current;
        _design = null;
        _selectedHole = null;
        _undoStack.Clear();
        _redoStack.Clear();
        ApplyInputToFields(_input);
        _canvas.LoadDesign(null);
        UpdateHoleCountStrip();
        _canvas.LoadSection(_input, zoomToFit: true);
        _schedule.Rows.Clear();
        _chargingGrid.Rows.Clear();
        _delayGrid.Rows.Clear();
        _summary.Items.Clear();
        ClearWarningsGrid();
        UpdateModelTree();
        UpdateUndoRedoButtons();
        RefreshComputeState();
        MarkDirty();
        _statusText.Text = $"Tunnel section applied: {_input.GeometryType}, {_input.Width:F2} m x {_input.Height:F2} m";
    }

    private void RefreshSectionPreview(bool zoomToFit = false)
    {
        if (_design is not null) return;
        try
        {
            _input = ReadInput();
            _canvas.LoadSection(_input, zoomToFit);
            UpdateModelTree();
        }
        catch
        {
            // The section preview should not interrupt typing into partially complete numeric fields.
        }
    }

    private void UpdateCanvasCoordinateStatus(CanvasCoordinateEventArgs e)
    {
        // Pointer movement updates only the cursor segment, so action messages stay visible.
        string sectionHint = _canvas.SectionViewEnabled ? "   | drag H-H / V-V to move the section planes" : "";
        string measure = e.MeasuredLength is double length ? $"   | Measure {length:F3} m" : "";
        _cursorStatus.Text = $"X {e.LocalX:0.000}   Y {e.LocalY:0.000} m{measure}{sectionHint}";
    }

    private void LoadSelectedExplosive()
    {
        if (_explosiveLibrary.SelectedItem is not ExplosiveProduct product) return;
        SetText("Manufacturer", product.Manufacturer);
        SetText("ProductName", product.ProductName);
        SetEnum("ExplosiveType", product.ExplosiveType);
        SetText("Density", product.Density);
        SetText("CartridgeDiameter", product.CartridgeDiameter);
        SetText("VOD", product.VOD);
        SetText("SpecificEnergy", product.SpecificEnergy);
        SetEnum("WaterResistance", product.WaterResistance);
        _statusText.Text = $"Loaded explosive template: {product.ProductName}";
        RefreshComputeState();
    }

    private void RefreshExplosiveLibrary()
    {
        ExplosiveProduct? selected = _explosiveLibrary.SelectedItem as ExplosiveProduct;
        _explosiveLibrary.Format -= FormatProductWithStatus; // DAT-9: the status stands beside every product
        _explosiveLibrary.Format += FormatProductWithStatus;
        _explosiveLibrary.DataSource = null;
        _explosiveLibrary.DataSource = _explosiveProducts.OrderBy(p => p.Manufacturer).ThenBy(p => p.ProductName).ToList();
        if (selected is not null)
        {
            foreach (object item in _explosiveLibrary.Items)
            {
                if (item is ExplosiveProduct product &&
                    product.Manufacturer.Equals(selected.Manufacturer, StringComparison.OrdinalIgnoreCase) &&
                    product.ProductName.Equals(selected.ProductName, StringComparison.OrdinalIgnoreCase))
                {
                    _explosiveLibrary.SelectedItem = item;
                    break;
                }
            }
        }
    }

    private ExplosiveProduct ReadCurrentExplosiveProduct() => new()
    {
        Id = _explosiveProducts.Count == 0 ? 1 : _explosiveProducts.Max(p => p.Id) + 1,
        Manufacturer = Str("Manufacturer", "User Defined"),
        ProductName = Str("ProductName", "Site explosive"),
        ExplosiveType = EnumValue("ExplosiveType", ExplosiveType.CartridgeEmulsion),
        Density = Num("Density", 1150),
        CartridgeDiameter = Num("CartridgeDiameter", 32),
        VOD = Num("VOD", 4500),
        SpecificEnergy = Num("SpecificEnergy", 3.2),
        WaterResistance = EnumValue("WaterResistance", WaterResistance.Good),
        VerificationStatus = VerificationStatus.UserDefined,
        IsUserDefined = true
    };

    private void SaveCurrentExplosiveProduct()
    {
        ExplosiveProduct product = ReadCurrentExplosiveProduct();
        int existing = _explosiveProducts.FindIndex(p =>
            p.Manufacturer.Equals(product.Manufacturer, StringComparison.OrdinalIgnoreCase) &&
            p.ProductName.Equals(product.ProductName, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0)
        {
            product.Id = _explosiveProducts[existing].Id;
            _explosiveProducts[existing] = product;
        }
        else
        {
            _explosiveProducts.Add(product);
        }
        RefreshExplosiveLibrary();
        MarkDirty();
        _statusText.Text = $"Saved explosive product: {product.ProductName}" + (StoreInUserLibrary([product]) ? " (user library)" : "");
    }

    private void ExportExplosiveCsv()
    {
        if (!ExportService.TryPickSavePath(this, "Explosive library CSV (*.csv)|*.csv",
                SafeFileName($"{Str("ProjectName", _input.ProjectName)}_explosives_{DateTime.Now:yyyyMMdd}") + ".csv", out string path)) return;
        ExplosiveCsvExporter.Write(path, MergeExplosiveProducts([.. _explosiveProducts, ReadCurrentExplosiveProduct()]));
        _statusText.Text = $"Exported explosive library CSV";
    }

    private void ImportExplosiveCsv()
    {
        if (!ExportService.TryImportCsv(this, "Explosive library CSV (*.csv)|*.csv|All files (*.*)|*.*",
                ExplosiveCsvExporter.ReadWithErrors, "Could not import explosive library.", "Import Explosives",
                "The selected CSV did not contain explosive product rows.", out List<ExplosiveProduct> imported,
                p => $"{p.Manufacturer} {p.ProductName} ({p.ExplosiveType}, {p.Density:0} kg/m³)")) return;

        List<ExplosiveProduct> merged = MergeExplosiveProducts([.. _explosiveProducts, .. imported]);
        _explosiveProducts.Clear();
        _explosiveProducts.AddRange(merged);
        RefreshExplosiveLibrary();
        MarkDirty();
        _statusText.Text = $"Imported {imported.Count} explosive products" + (StoreInUserLibrary(imported) ? " (user library)" : "");
    }

    private static List<ExplosiveProduct> MergeExplosiveProducts(IEnumerable<ExplosiveProduct> products) =>
        products
            .Where(p => !string.IsNullOrWhiteSpace(p.ProductName))
            .GroupBy(p => $"{p.Manufacturer}|{p.ProductName}", StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last())
            .OrderBy(p => p.Manufacturer)
            .ThenBy(p => p.ProductName)
            .ToList();

    private void RefreshNepalRockList()
    {
        NepalRockUnit? selected = _nepalRockList.SelectedItem as NepalRockUnit;
        _nepalRockList.DataSource = null;
        _nepalRockList.DataSource = _nepalRockUnits.OrderBy(r => r.GeologicalUnit).ThenBy(r => r.RockType.ToString()).ToList();
        if (selected is not null)
        {
            foreach (object item in _nepalRockList.Items)
            {
                if (item is NepalRockUnit unit &&
                    unit.GeologicalUnit.Equals(selected.GeologicalUnit, StringComparison.OrdinalIgnoreCase) &&
                    unit.RockType == selected.RockType)
                {
                    _nepalRockList.SelectedItem = item;
                    break;
                }
            }
        }
    }

    private void LoadSelectedNepalRock()
    {
        if (_nepalRockList.SelectedItem is not NepalRockUnit unit) return;
        SetEnum("RockType", unit.RockType);
        SetEnum("WeatheringGrade", unit.WeatheringGrade);
        SetText("UCS", unit.UCS);
        SetText("RMR", unit.RMR);
        SetText("QValue", unit.QValue);
        SetText("RQD", unit.RQD);
        SetText("JointSpacing", unit.JointSpacing);
        SetEnum("Groundwater", unit.Groundwater);
        SetBool("IsFoliated", unit.IsFoliated);
        SetBool("SqueezingRisk", unit.SqueezingRisk);
        _statusText.Text = $"Loaded Nepal rock unit: {unit.GeologicalUnit}";
        RefreshComputeState();
    }

    private NepalRockUnit ReadCurrentNepalRockUnit() => new()
    {
        Id = _nepalRockUnits.Count == 0 ? 1 : _nepalRockUnits.Max(r => r.Id) + 1,
        GeologicalUnit = $"{EnumValue("RockType", _input.RockType)} project unit - {EnumValue("WeatheringGrade", _input.WeatheringGrade)}",
        RockType = EnumValue("RockType", _input.RockType),
        WeatheringGrade = EnumValue("WeatheringGrade", _input.WeatheringGrade),
        UCS = Num("UCS", _input.UCS),
        RMR = Num("RMR", _input.RMR),
        QValue = Num("QValue", _input.QValue),
        RQD = Num("RQD", _input.RQD),
        JointSpacing = Num("JointSpacing", _input.JointSpacing),
        Groundwater = EnumValue("Groundwater", _input.Groundwater),
        IsFoliated = Bool("IsFoliated", _input.IsFoliated),
        SqueezingRisk = Bool("SqueezingRisk", _input.SqueezingRisk),
        SourceReference = "User-defined project record",
        Notes = "Created from current right-panel geology inputs."
    };

    private void SaveCurrentNepalRock()
    {
        NepalRockUnit unit = ReadCurrentNepalRockUnit();
        int existing = _nepalRockUnits.FindIndex(r =>
            r.GeologicalUnit.Equals(unit.GeologicalUnit, StringComparison.OrdinalIgnoreCase) &&
            r.RockType == unit.RockType &&
            r.WeatheringGrade == unit.WeatheringGrade);
        if (existing >= 0)
        {
            unit.Id = _nepalRockUnits[existing].Id;
            _nepalRockUnits[existing] = unit;
        }
        else
        {
            _nepalRockUnits.Add(unit);
        }

        RefreshNepalRockList();
        MarkDirty();
        _statusText.Text = $"Saved Nepal rock unit: {unit.GeologicalUnit}" + (StoreInUserLibrary([], [unit]) ? " (user library)" : "");
    }

    private void ExportNepalRockCsv()
    {
        if (!ExportService.TryPickSavePath(this, "Nepal rock database CSV (*.csv)|*.csv",
                SafeFileName($"{Str("ProjectName", _input.ProjectName)}_nepal_rock_units_{DateTime.Now:yyyyMMdd}") + ".csv", out string path)) return;
        NepalRockUnitCsvExporter.Write(path, MergeNepalRockUnits([.. _nepalRockUnits, ReadCurrentNepalRockUnit()]));
        _statusText.Text = "Exported Nepal rock database CSV";
    }

    /// <summary>ENG-21: a detonator series CSV (the columns of the shipped detonator_series.csv) goes into the user library;
    /// all or nothing, with the same preview as the other imports. The series then appears in the MS and LP lists.</summary>
    private void ImportDetonatorSeriesCsv()
    {
        if (!ExportService.TryImportCsv(this, "Detonator series CSV (*.csv)|*.csv|All files (*.*)|*.*",
                DetonatorSeriesCsv.ReadWithErrors, "Could not import detonator series.", "Import Detonator Series",
                "The selected CSV did not contain detonator series rows.", out List<DetonatorSeriesDefinition> imported,
                DetonatorSeriesCsv.Describe)) return;
        try
        {
            UserLibrary library = UserLibrary.Load();
            if (!library.TryAddDetonatorSeries(imported, out List<string> problems))
            {
                MessageBox.Show("Nothing was imported." + Environment.NewLine + string.Join(Environment.NewLine, problems), "Import Detonator Series", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            library.Save();
            library.PublishDetonatorSeries();
            _statusText.Text = $"Imported {imported.Count} detonator series (user library). Pick them under Delays and vibration.";
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _statusText.Text = "Not saved to the user library: " + ex.Message;
        }
    }

    private void ImportNepalRockCsv()
    {
        if (!ExportService.TryImportCsv(this, "Nepal rock database CSV (*.csv)|*.csv|All files (*.*)|*.*",
                NepalRockUnitCsvExporter.ReadWithErrors, "Could not import Nepal rock database.", "Import Nepal DB",
                "The selected CSV did not contain Nepal rock unit rows.", out List<NepalRockUnit> imported, u => u.ToString())) return;

        List<NepalRockUnit> merged = MergeNepalRockUnits([.. _nepalRockUnits, .. imported]);
        _nepalRockUnits.Clear();
        _nepalRockUnits.AddRange(merged);
        RefreshNepalRockList();
        MarkDirty();
        _statusText.Text = $"Imported {imported.Count} Nepal rock units" + (StoreInUserLibrary([], imported) ? " (user library)" : "");
    }

    private static List<NepalRockUnit> MergeNepalRockUnits(IEnumerable<NepalRockUnit> units) =>
        units
            .Where(u => !string.IsNullOrWhiteSpace(u.GeologicalUnit))
            .GroupBy(u => $"{u.GeologicalUnit}|{u.RockType}|{u.WeatheringGrade}", StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last())
            .OrderBy(u => u.GeologicalUnit)
            .ThenBy(u => u.RockType.ToString())
            .ToList();

    private void AddRow(TableLayoutPanel table, string label, Control input)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
        table.Controls.Add(input, 1, row);
    }

    private TextBox TextField(string key, object value)
    {
        TextBox box = new() { Dock = DockStyle.Top, Text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "" };
        box.TextChanged += (_, _) =>
        {
            MarkDirty();
            RefreshComputeState();
            RefreshSectionPreview();
        };
        _fields[key] = box;
        return box;
    }

    private ComboBox EnumField<T>(string key, T value) where T : struct, Enum
    {
        ComboBox combo = new() { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
        if (typeof(T) == typeof(GeometryType))
        {
            combo.Items.AddRange(TunnelSectionCatalog.BasicGeometryTypes.Cast<object>().ToArray());
            combo.Format += (_, e) =>
            {
                if (e.ListItem is GeometryType type)
                {
                    e.Value = TunnelSectionCatalog.DisplayName(type);
                }
            };
        }
        else if (typeof(T) == typeof(CutMethod))
        {
            combo.Items.AddRange(BlastDesignMethodCatalog.ProductionCutMethods.Cast<object>().ToArray());
            combo.Format += (_, e) =>
            {
                if (e.ListItem is CutMethod cut)
                {
                    e.Value = BlastDesignMethodCatalog.DisplayCut(cut);
                }
            };
            value = (T)(object)BlastDesignMethodCatalog.NormalizeProductionCut((CutMethod)(object)value);
        }
        else
        {
            combo.DataSource = Enum.GetValues<T>();
        }
        combo.SelectedItem = value;
        if (combo.SelectedIndex < 0 && combo.Items.Count > 0) combo.SelectedIndex = 0;
        combo.SelectedIndexChanged += (_, _) =>
        {
            MarkDirty();
            RefreshComputeState();
            RefreshSectionPreview(zoomToFit: key == "GeometryType");
        };
        _fields[key] = combo;
        return combo;
    }


    private async void OpenStartFromTemplate() =>
        await RunCommandAsync("Start from Template", async () =>
        {
            if (!await ConfirmContinueWithUnsavedChanges().ConfigureAwait(true)) return;
            _input = ReadInput();
            using StartFromTemplateDialog dlg = new(_input);
            if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Result is null) return;
            StartNewProjectFrom(dlg.Result);
        }).ConfigureAwait(true);

    /// <summary>
    /// UI-57: a template starts a new project. It used to replace the input of the open one, whose next Save then
    /// overwrote the file. All five readiness groups are confirmed by the dialog, so Compute is available at once.
    /// </summary>
    private void StartNewProjectFrom(DesignInput input)
    {
        ApplyNewProject();
        _input = input;
        _projectSettings.DefaultBlastDesignMethod = _input.BlastDesignMethod;
        ApplyInputToFields(_input);
        _canvas.LoadSection(_input, zoomToFit: true);
        MarkDirty();
        RefreshComputeState();
        _statusText.Text = "New project started from shape and template - all groups confirmed. Compute when ready.";
    }

    private void SaveAsTemplate()
    {
        _input = ReadInput();
        string suggested = string.IsNullOrWhiteSpace(_input.TunnelName)
            ? (_input.ProjectName.Length > 0 ? _input.ProjectName : "My design")
            : _input.TunnelName;

        using Form prompt = new()
        {
            Text = "Save as template", Size = new Size(400, 185),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent,
            Font = new Font("Segoe UI", 9f),
        };
        prompt.Controls.Add(new Label { Text = "Template name:", Location = new Point(10, 12), Size = new Size(120, 18) });
        TextBox nameBox = new() { Location = new Point(10, 32), Size = new Size(365, 23), Text = suggested };
        prompt.Controls.Add(nameBox);
        prompt.Controls.Add(new Label { Text = "Description (optional):", Location = new Point(10, 62), Size = new Size(160, 18) });
        TextBox descBox = new() { Location = new Point(10, 82), Size = new Size(365, 23) };
        prompt.Controls.Add(descBox);
        Button saveBtn   = new() { Text = "Save",   DialogResult = DialogResult.OK,     Location = new Point(210, 118), Size = new Size(80, 26) };
        Button cancelBtn = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(298, 118), Size = new Size(72, 26) };
        prompt.Controls.AddRange([saveBtn, cancelBtn]);
        prompt.AcceptButton = saveBtn;
        prompt.CancelButton = cancelBtn;
        prompt.AutoScaleMode = AutoScaleMode.Dpi; // UI-58: 96-dpi layout, scaled to the screen (set after the controls)
        prompt.AutoScaleDimensions = new SizeF(96F, 96F);

        if (prompt.ShowDialog(this) != DialogResult.OK) return;
        string name = nameBox.Text.Trim();
        if (name.Length == 0) return;

        RunCommand("Save as Template", () =>
        {
            DesignTemplates.SaveUserTemplate(name, descBox.Text.Trim(), _input);
            _statusText.Text = $"Template saved: {name}";
        });
    }

    private static DesignInput CloneInput(DesignInput source)
    {
        return source.Clone();
    }

    private void Compute()
    {
        if (!ConfirmRecomputeOverManualEdits()) return;
        RunCommand("Compute", ComputeCore);
    }

    private void ComputeCore()
    {
        _input = ReadInput();
        ComputeCoordinatorResult result = _computeCoordinator.Compute(_input);
        if (!result.IsValid)
        {
            ShowRequiredInputWorkflowPrompt(result.Validation);
            RefreshComputeState();
            return;
        }

        _design = result.Design!;
        _design.RequiresApproval = _projectSettings.RequireEngineerApprovalForExports; // the status starts as Draft
        _designStale = false;
        ClearUndoRedo();
        _canvas.LoadDesign(_design);
        ApplyCartridgeCountDefault(_design);
        UpdateHoleCountStrip();
        FillSchedule(_design);
        FillBlastParameterSchedule(_design);
        FillChargingSummary(_design);
        FillZoneOutputDetails(_design);
        FillMethodComparison(_input);
        FillDelaySequence(_design);
        FillSummary(_design);
        FillWarnings(_design);
        FillEstimate(_design);
        FillIntelligence();
        UpdateReportPreview(_design);
        UpdateModelTree();
        _addHoleButton.Enabled = true;
        MarkDirty();
        RefreshComputeState();
        _outputPage.LoadDesign(_design, stale: false);
        _outputPage.SelectMode("Model");
        _statusText.Text = "Computed. Round Sheet and reports are ready.";
    }

    private void ExportFieldResultsCsv()
    {
        if (!ExportService.TryPickSavePath(this, "Field result CSV (*.csv)|*.csv",
                SafeFileName($"{Str("ProjectName", _input.ProjectName)}_field_results_{DateTime.Now:yyyyMMdd}") + ".csv", out string path)) return;

        FieldResultCsvExporter.Write(path, _fieldResults, r => QualityForFieldResult(r).ToString());
        _statusText.Text = $"Exported {_fieldResults.Count} field results to CSV";
    }

    private void ExportConstructionGeometryCsv()
    {
        List<ConstructionEntity> entities = _canvas.GetConstructionEntities();
        if (entities.Count == 0)
        {
            MessageBox.Show("No construction/reference geometry has been drawn yet.", "Construction Geometry", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!ExportService.TryPickSavePath(this, "Construction geometry CSV (*.csv)|*.csv",
                SafeFileName($"{Str("ProjectName", _input.ProjectName)}_construction_geometry_{DateTime.Now:yyyyMMdd}") + ".csv", out string path)) return;

        ConstructionEntityCsvExporter.Write(path, entities);
        _statusText.Text = $"Exported {entities.Count} construction geometry entities to CSV";
    }

    private void ImportFieldResultsCsv()
    {
        if (!ExportService.TryImportCsv(this, "Field result CSV (*.csv)|*.csv|All files (*.*)|*.*",
                FieldResultCsvExporter.ReadWithErrors, "Could not import field results.", "Import Field Results",
                "The selected CSV did not contain field result rows.", out List<FieldResult> imported,
                r => $"{r.Chainage} {r.BlastDate:yyyy-MM-dd}, advance {r.ActualAdvance:0.00} m")) return;

        List<FieldResult> idSource = [.. _fieldResults];
        foreach (FieldResult result in imported)
        {
            // A round id from the CSV is kept only if it is positive and not already in use (DAT-2).
            if (result.BlastRoundId <= 0 || idSource.Any(r => r.BlastRoundId == result.BlastRoundId)) result.BlastRoundId = FieldResultIds.NextRoundId(idSource);
            result.FieldResultId = FieldResultIds.NextResultId(idSource);
            BindFieldResultToCurrentDesign(result);
            idSource.Add(result);
            if (string.IsNullOrWhiteSpace(result.Chainage)) result.Chainage = _input.Chainage;
            if (result.PlannedAdvance <= 0) result.PlannedAdvance = _design?.Input.Advance ?? _input.Advance;
            if (result.PullEfficiency <= 0 && result.PlannedAdvance > 0) result.PullEfficiency = result.ActualAdvance / result.PlannedAdvance;
        }

        _fieldResults.AddRange(imported);
        RefreshFieldResults();
        FillIntelligence();
        UpdateModelTree();
        MarkDirty();
        _statusText.Text = $"Imported {imported.Count} field results from CSV";
    }

    private void UpdateModelTree()
    {
        _modelTree.BeginUpdate();
        _modelTree.Nodes.Clear();
        TreeNode project = new($"{Str("ProjectName", _input.ProjectName)}");
        TreeNode tunnel = new($"{Str("TunnelName", _input.TunnelName)}");
        tunnel.Nodes.Add($"Chainage: {Str("Chainage", _input.Chainage)}");
        tunnel.Nodes.Add($"Geometry: {EnumValue("GeometryType", _input.GeometryType)}");
        tunnel.Nodes.Add($"Design method: {_projectSettings.DefaultBlastDesignMethod}");
        tunnel.Nodes.Add($"Rock: {EnumValue("RockType", _input.RockType)} / RMR {Num("RMR", _input.RMR):F0} / Q {Num("QValue", _input.QValue):F2}");
        tunnel.Nodes.Add($"Explosive: {Str("ProductName", _input.ExplosiveSnapshot.ProductName)}");

        TreeNode design = new(_design is null ? "Blast Design: Draft" : $"Blast Design: Computed ({_design.TotalHoles} holes)");
        if (_design is not null)
        {
            foreach (IGrouping<HoleGroupType, BlastHole> group in _design.Pattern.Holes.GroupBy(h => h.Group).OrderBy(g => g.Key.ToString()))
            {
                TreeNode groupNode = new($"{group.Key}: {group.Count()} holes");
                foreach (BlastHole hole in group.Take(12))
                {
                    TreeNode holeNode = new($"{hole.HoleId} | D{hole.DelayNumber} | {hole.ChargeKg:F2} kg") { Tag = hole };
                    groupNode.Nodes.Add(holeNode);
                }
                if (group.Count() > 12) groupNode.Nodes.Add($"... {group.Count() - 12} more");
                design.Nodes.Add(groupNode);
            }
        }

        TreeNode results = new($"Field Results: {_fieldResults.Count}");
        foreach (FieldResult result in _fieldResults.Take(8))
        {
            string cycle = result.TotalCycleTimeHours > 0 ? $" | cycle {result.TotalCycleTimeHours:F1} h" : "";
            results.Nodes.Add($"{result.BlastDate:yyyy-MM-dd} | {result.Chainage} | pull {result.PullEfficiency:P0}{cycle}");
        }

        List<ConstructionEntity> constructionEntities = _canvas.GetConstructionEntities();
        TreeNode construction = new($"Construction Geometry: {constructionEntities.Count}");
        for (int i = 0; i < constructionEntities.Count; i++)
        {
            ConstructionEntity entity = constructionEntities[i];
            construction.Nodes.Add($"{i + 1}. {entity.Type} | {ConstructionMetric(entity):F3} m | {FormatConstructionPoints(entity)}");
        }

        tunnel.Nodes.Add(design);
        tunnel.Nodes.Add(results);
        tunnel.Nodes.Add(construction);
        project.Nodes.Add(tunnel);
        _modelTree.Nodes.Add(project);
        project.Expand();
        tunnel.Expand();
        design.Expand();
        _modelTree.EndUpdate();
    }

    private void UpdateReportPreview(BlastDesign design)
    {
        _reportPreview.DocumentText = BuildUiReportHtml(design);
    }

    private string BuildUiReportHtml(BlastDesign design)
    {
        return ReportSetExporter.BuildHtmlWithAnnex(
            design,
            _fieldResults,
            _calibrationSuggestions,
            r => QualityForFieldResult(r).ToString(),
            _canvas.GetConstructionEntities());
    }

    /// <summary>Number of field results left out of calibration because they are not bound to a design
    /// snapshot (files written before 1.7, or recorded before any design existed). Set by BuildLearningRecords.</summary>
    private int _unboundResultCount;

    /// <summary>Records a result under the design that is on screen: the stored snapshot of it (appended when
    /// there is none) is the design the result is evaluated against from now on (DAT-2). With no design
    /// computed yet the result stays unbound.</summary>
    private void BindFieldResultToCurrentDesign(FieldResult result)
    {
        if (_design is null) return;
        DesignSnapshotReason reason = _design.Pattern.Holes.Any(h => h.IsManual) ? DesignSnapshotReason.ManuallyEdited : DesignSnapshotReason.Computed;
        DesignSnapshotService.BindResult(result, _designSnapshots, _design, reason);
    }

    /// <summary>The features of the design this result was fired under; for an unbound result only what the
    /// result itself carries (no rock class, no hole count), never today's design.</summary>
    private LearningFeatureSnapshot FeaturesForFieldResult(FieldResult result) =>
        DesignSnapshotService.FeaturesFor(result, _designSnapshots) ?? LearningFeatures.FromResultOnly(result);

    private List<LearningRecord> BuildLearningRecords()
    {
        LearningPairing pairing = LearningPairer.Pair(_fieldResults, r => DesignSnapshotService.FeaturesFor(r, _designSnapshots));
        _unboundResultCount = pairing.UnboundCount;
        return pairing.Records;
    }

    private LearningFeatureSnapshot CurrentLearningSnapshot()
    {
        if (_design is null)
        {
            DesignInput input = ReadInput();
            return new LearningFeatureSnapshot
            {
                GeometryType = input.GeometryType,
                RockType = input.RockType,
                WeatheringGrade = input.WeatheringGrade,
                RQD = input.RQD,
                RMR = input.RMR,
                QValue = input.QValue,
                GroundwaterCondition = input.Groundwater,
                CutMethod = input.CutMethod,
                ExcavationMethod = input.ExcavationMethod,
                DrillingEquipment = input.DrillingEquipment,
                PlannedAdvance = input.Advance,
                TunnelDriveAzimuthDeg = input.AzimuthDegrees,
                DominantDipDirectionDeg = input.DominantDipDirectionDeg,
                DominantDipAngleDeg = input.DominantDipAngleDeg
            };
        }

        return LearningFeatures.FromDesign(_design);
    }

    private DataQualityGrade QualityForFieldResult(FieldResult result) =>
        DataQualityChecker.Score(result, FeaturesForFieldResult(result));

    private DesignInput ReadInput()
    {
        DesignInput input = DesignInputClone.From(_input);
        input.CouplingRatio = input.HoleDiameter > 0 ? input.ExplosiveSnapshot.CartridgeDiameter / input.HoleDiameter : 0;
        return input;
    }

    /// <summary>The "n pcs" label per hole is on for faces up to 25 m2 and off above (clutter), until the user sets it.
    /// UI-31: this was decided once at start-up, before any design existed, and so was always on.</summary>
    private void ApplyCartridgeCountDefault(BlastDesign design)
    {
        if (!_cartridgeCountChosen) _canvas.SetDisplayOption(CanvasDisplayOptions.CartridgeCount, design.FaceArea <= 25.0);
    }

    private void UpdateHoleCountStrip()
    {
        if (_design is null)
        {
            _holeCountStrip.Text = "Hole counts: compute a design.";
            return;
        }
        Dictionary<HoleGroupType, int> groups = _design.Pattern.Holes
            .GroupBy(h => h.Group)
            .ToDictionary(g => g.Key, g => g.Count());
        int cut     = groups.GetValueOrDefault(HoleGroupType.Cut);
        int empty   = groups.GetValueOrDefault(HoleGroupType.Empty);
        int stoping = groups.GetValueOrDefault(HoleGroupType.Stoping);
        int contour = groups.GetValueOrDefault(HoleGroupType.Contour);
        int aux     = groups.GetValueOrDefault(HoleGroupType.Auxiliary);
        int lifter  = groups.GetValueOrDefault(HoleGroupType.Lifter);
        int charged = _design.Pattern.Holes.Count(h => !h.IsEmpty);
        _holeCountStrip.Text =
            $"Total {_design.TotalHoles}  │  Charged {charged}  ││  Cut {cut}  │  Empty {empty}  │  Stoping {stoping}  │  Contour {contour}  │  Auxiliary {aux}  │  Lifter {lifter}";
        _toolTip.SetToolTip(_holeCountStrip, _holeCountStrip.Text); // the strip shortens it on a narrow window
    }

    private void RefreshComputeState()
    {
        UpdateTitle();
        DesignInput input = _input;
        bool project = !string.IsNullOrWhiteSpace(input.ProjectName) && !string.IsNullOrWhiteSpace(input.TunnelName);
        bool geometry = input.SectionDefinitionConfirmed && input.Width > 0 && input.Height > 0 && input.Advance > 0;
        bool geology = input.RockMassQualityConfirmed && BlastabilityMapper.HasRockInput(input);
        bool drillingExplosive = input.DrillingDetailsConfirmed && input.ExplosiveDetailsConfirmed && input.HoleDiameter > 0 && input.EmptyHoleDiameter > 0
            && input.ExplosiveSnapshot is { Density: > 0, CartridgeDiameter: > 0 }
            && !string.IsNullOrWhiteSpace(input.ExplosiveSnapshot.ProductName);
        bool canCompute = CanComputeFromFields();
        bool chargingFiring = input.FiringDetailsConfirmed && input.MaxChargePerDelay >= 0;
        _computeButton.Enabled = canCompute;
        IReadOnlyList<string> computeMissing = canCompute ? [] : ComputeMissingItems();
        _ribbon.SetCommandState(canCompute, _design is not null, _designStale);
        _ribbon.SetStepStates(new RibbonShellControl.StepStates(input.SectionDefinitionConfirmed, input.RockMassQualityConfirmed,
            input.DrillingDetailsConfirmed, input.ExplosiveDetailsConfirmed, input.FiringDetailsConfirmed, _warningCount));
        _computeButton.ToolTipText = canCompute
            ? _designStale ? "Recompute stale blast design." : "Compute blast design."
            : "Cannot compute yet: " + string.Join(" ", computeMissing.Take(3));

        if (_workflowLabels.Count == 0)
        {
            RefreshDesignBasis();
            return;
        }

        bool[] states = new bool[] { project, geometry, geology, drillingExplosive, chargingFiring, canCompute, _design is not null };
        for (int i = 0; i < _workflowLabels.Count && i < states.Length; i++)
        {
            _workflowLabels[i].BackColor  = states[i] ? Color.FromArgb(218, 240, 220) : Color.FromArgb(255, 244, 211);
            _workflowLabels[i].ForeColor  = Color.FromArgb(35, 45, 55);
            _workflowLabels[i].ToolTipText = states[i] ? "Complete — click to review" : "Needs input — click to open";
        }
        if (_workflowLabels.Count > 5)
        {
            _workflowLabels[5].BackColor  = canCompute ? Color.FromArgb(38, 120, 180) : Color.FromArgb(200, 210, 220);
            _workflowLabels[5].ForeColor  = canCompute ? Color.White : Color.FromArgb(110, 120, 130);
            _workflowLabels[5].ToolTipText = canCompute ? "Ready — click to compute" : "Complete steps 1–5 first: " + string.Join(", ", computeMissing.Take(3));
        }
        RefreshDesignBasis();
    }

    /// <summary>UI-3: in-panel charging/timing edits. Applies the edit to the current input, marks the
    /// design stale and recomputes straight away when a design already exists (phase-panel rule:
    /// the canvas always shows the live design, no modal dialog).</summary>
    private void ApplyPhasePanelEdit(Action<DesignInput> edit, string status)
    {
        _input = ReadInput();
        edit(_input);
        ApplyInputToFields(_input);
        MarkDesignStale(status);
        if (_design is not null) Compute();
        else RefreshSectionPreview(zoomToFit: true);
    }

    private static string RomanClass(int rockClass) => rockClass switch
    {
        1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", 6 => "VI", _ => ""
    };

    /// <summary>UI-60: status-bar readouts derived from the current input, design and selection.</summary>
    private void UpdateStatusReadouts()
    {
        _selectionStatus.Text = _selectedHole is null ? "Selection: none" : "Selection: 1 hole";
        _selectionStatus.ToolTipText = _selectedHole?.HoleId ?? "";

        if (_design is null)
        {
            _checksStatus.Text = "Checks: -";
        }
        else
        {
            int errors = _design.Warnings.Count(w => w.Severity == WarningSeverity.Error);
            int warnings = _design.Warnings.Count(w => w.Severity == WarningSeverity.Warning);
            int info = _design.Warnings.Count(w => w.Severity == WarningSeverity.Info);
            _checksStatus.Text = (errors > 0 ? $"✕ {errors}  " : "") + $"▲ {warnings}  i {info}";
            _checksStatus.ToolTipText = $"{errors} errors, {warnings} warnings, {info} info. Click to open the Warnings table.";
        }

        string method = _design is not null
            ? _design.MethodModel == MethodModel.SwedishLangefors ? "Swedish V-cut" : "NTNU parallel cut"
            : _input.CutMethod == CutMethod.Wedge ? "Swedish V-cut" : "NTNU parallel cut";
        int rockClass = BlastabilityMapper.ResolveRockClass(_input);
        _methodStatus.Text = rockClass > 0 ? $"{method} · Class {RomanClass(rockClass)}" : method;

        if (_design is null)
        {
            _stateStatus.Text = "Draft";
        }
        else _stateStatus.Text = _designStale ? "Stale" : $"Computed {_design.ComputedAt:HH:mm}";
        _ribbon.SetDesignSummary(_methodStatus.Text, _design is null ? "Not computed" : _designStale ? "Stale - recompute" : _stateStatus.Text);
    }

    /// <summary>UI-60: status and live text of each workflow step, from the inputs, the design and its warnings.</summary>
    private void UpdatePhaseSteps()
    {
        DesignInput input = _input;
        BlastDesign? design = _design;
        Dictionary<DesignPhase, PhaseStepInfo> steps = [];

        PhaseStepInfo WithWarnings(DesignPhase phase, PhaseStepStatus status, string meta)
        {
            DesignWarning? first = design?.Warnings
                .Where(w => w.Severity >= WarningSeverity.Warning && w.FixPhase() is { } fix && (int)fix == (int)phase)
                .OrderByDescending(w => w.Severity).ThenBy(w => w.Code).FirstOrDefault();
            return first is null ? new PhaseStepInfo(status, meta) : new PhaseStepInfo(PhaseStepStatus.Warning, meta);
        }

        string area = "";
        try { area = $"{GeometryCalculator.Compute(input).Area:0.#} m²"; } catch { }
        steps[DesignPhase.Profile] = WithWarnings(DesignPhase.Profile,
            input.SectionDefinitionConfirmed ? PhaseStepStatus.Done : PhaseStepStatus.Todo, input.SectionDefinitionConfirmed ? area : "");

        bool rockDone = input.RockMassQualityConfirmed && BlastabilityMapper.HasRockInput(input);
        int rockClass = BlastabilityMapper.ResolveRockClass(input);
        steps[DesignPhase.Rock] = WithWarnings(DesignPhase.Rock,
            rockDone ? PhaseStepStatus.Done : PhaseStepStatus.Todo, rockDone && rockClass > 0 ? $"Class {RomanClass(rockClass)}" : "");

        bool computed = design is not null;
        PhaseStepInfo Derived(DesignPhase phase, bool inputsDone, string meta)
        {
            if (computed && _designStale) return new PhaseStepInfo(PhaseStepStatus.Warning, "stale");
            return WithWarnings(phase, computed && inputsDone ? PhaseStepStatus.Done : PhaseStepStatus.Todo, computed ? meta : "");
        }

        steps[DesignPhase.Pattern] = Derived(DesignPhase.Pattern, input.DrillingDetailsConfirmed, $"{design?.TotalHoles ?? 0} holes");
        steps[DesignPhase.Charging] = Derived(DesignPhase.Charging, input.ExplosiveDetailsConfirmed, $"{design?.TotalExplosiveKg ?? 0:0.#} kg");

        DesignWarning? timingWarning = design?.Warnings
            .Where(w => w.Severity >= WarningSeverity.Warning && w.FixPhase() is { } fix && fix == WarningPhase.Timing)
            .OrderByDescending(w => w.Severity).ThenBy(w => w.Code).FirstOrDefault();
        int delaySteps = design?.Pattern.Holes.Where(h => !h.IsEmpty).Select(h => h.DelayNumber).Distinct().Count() ?? 0;
        PhaseStepInfo timing = Derived(DesignPhase.Timing, input.FiringDetailsConfirmed, $"{delaySteps} delays");
        steps[DesignPhase.Timing] = timingWarning is not null && timing.Status == PhaseStepStatus.Warning && timing.Meta != "stale"
            ? new PhaseStepInfo(PhaseStepStatus.Warning, timingWarning.Code) : timing;

        bool approved = design is not null && !_designStale && DesignApproval.IsApproved(design);
        steps[DesignPhase.RoundSheet] = design is null
            ? new PhaseStepInfo(PhaseStepStatus.Todo, "")
            : WithWarnings(DesignPhase.RoundSheet, approved ? PhaseStepStatus.Done : PhaseStepStatus.Todo, approved ? "approved" : "not approved");
        _phaseStrip.SetSteps(steps);
    }

    private void RefreshDesignBasis()
    {
        _designBasis.MissingItems = CanComputeFromFields() ? [] : ComputeMissingItems().Where(m => !m.StartsWith("All required inputs", StringComparison.Ordinal)).ToList();
        _designBasis.LoadDesignBasis(_input, _design, _designStale);
        if (_selectedHole is not null && (_design is null || !_design.Pattern.Holes.Contains(_selectedHole))) _selectedHole = null;
        _designBasis.SetSelectedHole(_selectedHole, _design);
        _modelTreePanel.LoadModel(_input, _design);
        UpdatePhaseSteps();
        UpdateStatusReadouts();
        UpdateStartCard();
        _phaseProperties.LoadPhase(_activePhase, _input, _design, _designStale);
    }

    private string Str(string key, string fallback)
    {
        if (_fields.TryGetValue(key, out Control? c) && c is TextBox box) return box.Text.Trim();
        return fallback;
    }

    private double Num(string key, double fallback)
    {
        if (!_fields.TryGetValue(key, out Control? c) || c is not TextBox box) return fallback;
        string text = box.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) return 0;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double invariant)) return invariant;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double local)) return local;
        return fallback;
    }

    private T EnumValue<T>(string key, T fallback) where T : struct, Enum
    {
        if (_fields.TryGetValue(key, out Control? c) && c is ComboBox combo && combo.SelectedItem is T value) return value;
        return fallback;
    }

    private bool Bool(string key, bool fallback)
    {
        if (_fields.TryGetValue(key, out Control? c) && c is CheckBox check) return check.Checked;
        return fallback;
    }

    private void FillSchedule(BlastDesign design)
    {
        _schedule.Columns.Clear();
        foreach (string col in new[] { "HoleID", "Group", "X", "Y", "BottomX", "BottomY", "BottomAdvance", "RealX", "RealY", "RealZ", "BottomRealX", "BottomRealY", "BottomRealZ", "Length", "Dia", "Angle", "Charge", "ChargeComb", "BottomCharge", "ColumnCharge", "BottomLen", "ColumnLen", "BottomCart", "ColumnCart", "Delay", "Delay_ms", "Remarks", "M" }) _schedule.Columns.Add(col, col);
        foreach (DataGridViewColumn column in _schedule.Columns)
        {
            column.ReadOnly = column.Name is "HoleID" or "BottomX" or "BottomY" or "BottomAdvance" or "RealX" or "RealY" or "RealZ" or "BottomRealX" or "BottomRealY" or "BottomRealZ" or "ChargeComb" or "BottomCharge" or "ColumnCharge" or "BottomLen" or "ColumnLen" or "BottomCart" or "ColumnCart" or "Delay_ms" or "M";
            // Screen: spec §9 readable columns + Remarks (engineer notes) + M (manual-edit flag)
            column.Visible = column.Name is "HoleID" or "Group" or "X" or "Y" or "Dia" or "Length" or "Angle" or "Charge" or "Delay" or "Delay_ms" or "Remarks" or "M";
        }
        if (_schedule.Columns["X"] is DataGridViewColumn xCol) xCol.HeaderText = "X (m)";
        if (_schedule.Columns["Y"] is DataGridViewColumn yCol) yCol.HeaderText = "Y (m)";
        if (_schedule.Columns["Dia"] is DataGridViewColumn diaCol) diaCol.HeaderText = "Dia (mm)";
        if (_schedule.Columns["Length"] is DataGridViewColumn lenCol) lenCol.HeaderText = "Length (m)";
        if (_schedule.Columns["Angle"] is DataGridViewColumn angleCol) angleCol.HeaderText = "Angle (deg)";
        if (_schedule.Columns["Charge"] is DataGridViewColumn chargeCol) chargeCol.HeaderText = "Charge (kg)";
        if (_schedule.Columns["Delay"] is DataGridViewColumn delayNumCol) delayNumCol.HeaderText = "Delay #";
        if (_schedule.Columns["Delay_ms"] is DataGridViewColumn delayMsCol) delayMsCol.HeaderText = "Delay (ms)";
        // Every visible column fits its header (UI-29) and keeps that width; the engineer's notes take the rest (UI-31).
        Font headerFont = _schedule.ColumnHeadersDefaultCellStyle.Font ?? _schedule.Font;
        foreach (DataGridViewColumn column in _schedule.Columns)
        {
            if (!column.Visible) continue;
            int headerWidth = TextRenderer.MeasureText(column.HeaderText, headerFont).Width + 16;
            if (column.Name == "Remarks")
            {
                column.MinimumWidth = headerWidth * 2;
                continue;
            }
            column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            column.Width = Math.Max(headerWidth, column.Name is "X" or "Y" or "Group" ? TextRenderer.MeasureText("Auxiliary", _schedule.Font).Width + 12 : 0);
        }
        _schedule.Rows.Clear();
        foreach (BlastHole h in design.Pattern.Holes)
        {
            int rowIndex = _schedule.Rows.Add();
            FillScheduleRow(_schedule.Rows[rowIndex], h);
            _schedule.Rows[rowIndex].Tag = h;
        }
        EngineeringGrid.ApplyColumnConventions(_schedule);
        if (_zoneFilter is not null) ApplyZoneFilter();
        if (_selectedHole is not null && _designBasis.IsHandleCreated) _designBasis.SetSelectedHole(_selectedHole, _design);
    }

    private void FillScheduleRow(DataGridViewRow row, BlastHole hole)
    {
        foreach (DataGridViewColumn column in _schedule.Columns)
            row.Cells[column.Index].Value = ScheduleCellText(hole, column.Name);
    }

    private static string ScheduleCellText(BlastHole h, string column) => column switch
    {
        "HoleID" => h.HoleId,
        "Group" => h.Group.ToString(),
        "X" => F(h.X),
        "Y" => F(h.Y),
        "BottomX" => F(h.BottomX),
        "BottomY" => F(h.BottomY),
        "BottomAdvance" => F(h.BottomAdvance),
        "RealX" => F(h.RealX),
        "RealY" => F(h.RealY),
        "RealZ" => F(h.RealZ),
        "BottomRealX" => F(h.BottomRealX),
        "BottomRealY" => F(h.BottomRealY),
        "BottomRealZ" => F(h.BottomRealZ),
        "Length" => F(h.Length, 2),
        "Dia" => F(h.Diameter, 0),
        "Angle" => F(h.Angle, 1),
        "Charge" => F(h.ChargeKg, 2),
        "ChargeComb" => h.ChargeCombinationId,
        "BottomCharge" => F(h.BottomChargeKg, 2),
        "ColumnCharge" => F(h.ColumnChargeKg, 2),
        "BottomLen" => F(h.BottomChargeLength, 2),
        "ColumnLen" => F(h.ColumnChargeLength, 2),
        "BottomCart" => F(h.BottomCartridgeCount, 1),
        "ColumnCart" => F(h.ColumnCartridgeCount, 1),
        "Delay" => h.DelayNumber.ToString(CultureInfo.InvariantCulture),
        "Delay_ms" => F(h.DelayTimeMs, 1),
        "Remarks" => h.Remarks ?? "",
        "M" => h.IsManual ? "M" : "",
        _ => ""
    };

    private void FillBlastParameterSchedule(BlastDesign design)
    {
        _blastParameterGrid.Columns.Clear();
        foreach (string col in new[]
        {
            "Hole type",
            "Detonator No.",
            "Delay (ms)",
            "Depth (m)",
            "Holes",
            "Drilled (m)",
            "Explosive",
            "Cartridge (mm)",
            "Nos",
            "Total (kg)",
            "Remarks"
        })
        {
            _blastParameterGrid.Columns.Add(col, col);
        }

        _blastParameterGrid.Rows.Clear();
        foreach (BlastParameterRow row in EngineeringBlastParameterSchedule.Build(design))
        {
            _blastParameterGrid.Rows.Add(
                row.Name,
                row.DetonatorNo,
                row.DelayMsLabel,
                F(row.AverageLengthM, 2),
                row.HoleCount,
                F(row.DrilledM, 1),
                row.Explosive,
                row.Cartridge,
                row.TotalCartridges > 0 ? F(row.TotalCartridges, 0) : "-",
                row.TotalChargeKg > 0 ? F(row.TotalChargeKg, 2) : "-",
                row.Remarks);
        }

        string summary =
            $"Dia {design.Input.HoleDiameter:0.#} mm; advance {design.Input.Advance:0.##} m; " +
            $"q {design.ChargeConcentration:0.###} kg/m; SC {design.SpecificCharge:0.###} kg/m3; " +
            $"area {design.FaceArea:0.##} m2; volume {design.ExcavationVolume:0.##} m3; " +
            $"holes {design.SpecificHole:0.###} /m3; drilling {design.SpecificDrilling:0.###} m/m3";
        int totalRow = _blastParameterGrid.Rows.Add(
            "TOTAL",
            "",
            "",
            "",
            design.TotalHoles,
            F(design.TotalDrillingMetres, 1),
            "",
            "",
            "",
            F(design.TotalExplosiveKg, 2),
            summary);
        _blastParameterTotalRowFont ??= new Font(_blastParameterGrid.Font, FontStyle.Bold);
        _blastParameterGrid.Rows[totalRow].DefaultCellStyle.Font = _blastParameterTotalRowFont;

        if (_blastParameterGrid.Columns["Hole type"] is DataGridViewColumn zoneCol) zoneCol.FillWeight = 30;
        if (_blastParameterGrid.Columns["Detonator No."] is DataGridViewColumn detCol) detCol.FillWeight = 14;
        if (_blastParameterGrid.Columns["Delay (ms)"] is DataGridViewColumn delayCol) delayCol.FillWeight = 14;
        if (_blastParameterGrid.Columns["Nos"] is DataGridViewColumn nosCol) nosCol.FillWeight = 9;
        if (_blastParameterGrid.Columns["Remarks"] is DataGridViewColumn remarksCol) remarksCol.FillWeight = 34;
        EngineeringGrid.ApplyColumnConventions(_blastParameterGrid);
        _blastParameterGrid.AutoResizeRows(DataGridViewAutoSizeRowsMode.AllCells);
    }

    /// <summary>
    /// UI-31: applies one edited schedule cell, under the same rules as the Hole Details editor
    /// (<see cref="HoleEditing.Validate"/>). Only the edited field is written: the cells show rounded text, so reading
    /// the whole row back would shift the other values, and an unchanged cell is no edit at all.
    /// Returns false, with the row restored, when nothing changed or the entry is not valid.
    /// </summary>
    private bool ApplyScheduleEdit(int rowIndex, int columnIndex)
    {
        if (_design is null || rowIndex < 0 || rowIndex >= _schedule.Rows.Count || columnIndex < 0 || columnIndex >= _schedule.Columns.Count) return false;
        if (_schedule.Rows[rowIndex].Tag is not BlastHole hole) return false;
        DataGridViewRow row = _schedule.Rows[rowIndex];
        string column = _schedule.Columns[columnIndex].Name;
        string text = (Convert.ToString(row.Cells[columnIndex].Value, CultureInfo.InvariantCulture) ?? "").Trim();
        if (text == ScheduleCellText(hole, column).Trim())
        {
            FillScheduleRow(row, hole);
            return false;
        }

        string? error = column switch
        {
            "Remarks" => null,
            "Group" => Enum.TryParse(text, true, out HoleGroupType group) && Enum.IsDefined(group) && !char.IsDigit(text[0])
                ? null
                : $"\"{text}\" is not a hole group. Use {string.Join(", ", Enum.GetNames<HoleGroupType>())}.",
            _ => HoleEditing.TryParseNumber(text, out _) ? null : $"\"{text}\" is not a valid number."
        };
        if (error is null && column is not "Remarks") error = ApplyScheduleValue(hole, column, text);
        if (error is not null)
        {
            FillScheduleRow(row, hole);
            ShowScheduleEditError(rowIndex, columnIndex, $"{hole.HoleId}: {error} Value not changed.");
            return false;
        }
        if (column == "Remarks") hole.Remarks = text;

        hole.IsManual = true;
        // The bottom/column split is rebuilt only when something it depends on changed.
        if (column is "Group" or "Length" or "Charge") RecalculateChargingSegments(hole, _design.Input);
        UpdateRealCoordinates(hole, _design.Input);
        DesignEngine.AssignChargeCombinationIds(_design.Pattern.Holes);
        FillScheduleRow(row, hole);
        SelectHole(hole);
        RefreshDerivedViews();
        MarkDirty();
        return true;
    }

    /// <summary>Validates and writes one value. Returns the reason when it is refused; the hole is then untouched.</summary>
    private string? ApplyScheduleValue(BlastHole hole, string column, string text)
    {
        _ = HoleEditing.TryParseNumber(text, out double number); // ApplyScheduleEdit has already refused text that is not a number
        HoleEditValues values = new(hole.Group, hole.X, hole.Y, hole.Length, hole.Diameter, hole.Angle, hole.ChargeKg, hole.StemLength, hole.DelayNumber);
        switch (column)
        {
            case "Group": values = values with { Group = Enum.Parse<HoleGroupType>(text, true) }; break;
            case "X": values = values with { X = number }; break;
            case "Y": values = values with { Y = number }; break;
            case "Length": values = values with { Length = number }; break;
            case "Dia": values = values with { Diameter = number }; break;
            case "Angle": values = values with { Angle = number }; break;
            case "Charge": values = values with { ChargeKg = number }; break;
            case "Delay": values = values with { DelayNumber = number }; break;
            default: return $"{column} is calculated and cannot be edited.";
        }

        List<string> errors = HoleEditing.Validate(_design!.Input, values, checkCollar: column is "X" or "Y");
        if (column == "Charge" && values.Group == HoleGroupType.Empty && number > 0)
            errors.Add("An Empty (relief) hole carries no charge; change its group first.");
        if (errors.Count > 0) return string.Join(" ", errors);

        // ENG-34: the delay number is the firing group; the detonator follows the group, never the other way round.
        if (column == "Delay")
        {
            return DetonatorPlanEngine.TryJoinFiringGroup(_design.Pattern.Holes, hole, (int)number)
                ? null
                : $"Delay {number:0} is not an existing firing group.";
        }

        hole.Group = values.Group;
        hole.X = values.X;
        hole.Y = values.Y;
        hole.Length = values.Length;
        hole.Diameter = values.Diameter;
        hole.Angle = values.Angle;
        hole.ChargeKg = values.Group == HoleGroupType.Empty ? 0 : values.ChargeKg;
        // A relief hole has no detonator either; otherwise the field lists would show a cap in an empty hole.
        if (column == "Group" && hole.IsEmpty) DetonatorPlanEngine.TryJoinFiringGroup(_design.Pattern.Holes, hole, 0);
        return null;
    }

    private void ShowScheduleEditError(int rowIndex, int columnIndex, string message)
    {
        _statusText.Text = message;
        if (UnattendedMode || !_schedule.IsHandleCreated) return;
        Rectangle cell = _schedule.GetCellDisplayRectangle(columnIndex, rowIndex, cutOverflow: true);
        _toolTip.Show(message, _schedule, cell.Left, cell.Bottom + 2, 6000);
    }

    private void SelectHoleFromSchedule()
    {
        if (_schedule.SelectedRows.Count == 0) return;
        if (_schedule.SelectedRows[0].Tag is BlastHole hole) SelectHole(hole);
    }

    private void SelectHole(BlastHole hole)
    {
        _selectedHole = hole;
        _addHoleButton.Enabled = _design is not null;
        _editHoleButton.Enabled = true;
        _deleteHoleButton.Enabled = true;
        _canvas.SelectHole(hole.HoleId);
        _designBasis.SetSelectedHole(hole, _design);
        UpdateStatusReadouts();
        foreach (DataGridViewRow row in _schedule.Rows)
        {
            if (ReferenceEquals(row.Tag, hole) && row.Visible && !row.Selected)
            {
                row.Selected = true;
                if (row.Index >= 0) _schedule.FirstDisplayedScrollingRowIndex = Math.Max(0, row.Index);
                break;
            }
        }
        _statusText.Text = $"Selected {hole.HoleId}: {hole.Group}, D{hole.DelayNumber}, {hole.ChargeKg:F2} kg";
    }

    private void AddHole()
    {
        if (_design is null)
        {
            MessageBox.Show("Compute a blast design first, then add manual holes to the pattern.", "Add Hole", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        List<HoleState> before = CaptureHoleStates();
        BlastHole template = _selectedHole ?? _design.Pattern.Holes.LastOrDefault(h => !h.IsEmpty) ?? _design.Pattern.Holes.LastOrDefault() ?? new BlastHole();
        BlastHole hole = new()
        {
            HoleId = NextHoleId(_design.Pattern.Holes, template.Group),
            Group = template.Group == HoleGroupType.Empty ? HoleGroupType.Stoping : template.Group,
            X = Math.Round(template.X + 0.25, 3),
            Y = Math.Round(template.Y, 3),
            Length = template.Length > 0 ? template.Length : _design.Input.Advance,
            Diameter = template.Diameter > 0 ? template.Diameter : _design.Input.HoleDiameter,
            Angle = template.Angle,
            ChargeKg = template.Group == HoleGroupType.Empty ? 0 : template.ChargeKg,
            DelayNumber = template.DelayNumber,
            DetonatorSeries = template.DetonatorSeries,
            DetonatorIntervalNumber = template.DetonatorIntervalNumber,
            DelayTimeMs = template.DelayTimeMs,
            DetonatorLabel = template.DetonatorLabel,
            StemLength = template.StemLength > 0 ? template.StemLength : _design.Input.StemLength,
            Remarks = "Manual hole added by engineer",
            IsManual = true
        };
        RecalculateChargingSegments(hole, _design.Input);
        UpdateRealCoordinates(hole, _design.Input);
        _design.Pattern.Holes.Add(hole);
        CommitUndo(before);
        FillSchedule(_design);
        SelectHole(hole);
        RefreshDerivedViews();
        MarkDirty();
        _statusText.Text = $"Added manual hole {hole.HoleId}";
    }

    private void StartHoleOnLineTool()
    {
        if (_design is null)
        {
            MessageBox.Show("Compute a blast design first, then use Hole on Line to add manual holes.", "Hole on Line", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using HolesOnLineDialog dlg = new(_selectedHole);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        // ENG-34: placed holes join an existing firing group; refuse a delay number that is none.
        if (!FiringGroupExists(dlg.DelayNumber))
        {
            _statusText.Text = $"Delay {dlg.DelayNumber} is not an existing firing group; no holes placed";
            MessageBox.Show(_statusText.Text + ".", "Hole on Line", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _pendingHoleLine = dlg;
        _canvas.SetDraftTool(CanvasDraftTool.HoleLine);
        _statusText.Text = $"Click start point, then end point on canvas to place {dlg.HoleCount} {dlg.Group} holes";
    }

    private bool FiringGroupExists(int delayNumber) =>
        _design is not null
        && DetonatorPlanEngine.TryJoinFiringGroup(_design.Pattern.Holes, new BlastHole { Group = HoleGroupType.Stoping }, delayNumber);

    private void PlaceHolesOnLine(System.Drawing.PointF p1, System.Drawing.PointF p2)
    {
        HolesOnLineDialog? dlg = _pendingHoleLine;
        _pendingHoleLine = null;
        if (dlg is null || _design is null) return;

        int n = dlg.HoleCount;
        double dx = (p2.X - p1.X) / (n - 1);
        double dy = (p2.Y - p1.Y) / (n - 1);
        List<HoleState> before = CaptureHoleStates();
        BlastHole? last = null;
        for (int i = 0; i < n; i++)
        {
            double x = Math.Round(p1.X + i * dx, 3);
            double y = Math.Round(p1.Y + i * dy, 3);
            BlastHole hole = new()
            {
                HoleId = NextHoleId(_design.Pattern.Holes, dlg.Group),
                Group = dlg.Group,
                X = x,
                Y = y,
                Length = dlg.LengthM,
                Diameter = dlg.DiameterMm,
                Angle = 0,
                StemLength = _design.Input.StemLength,
                Remarks = "Hole on Line",
                IsManual = true
            };
            if (!DetonatorPlanEngine.TryJoinFiringGroup(_design.Pattern.Holes, hole, dlg.DelayNumber))
            {
                _statusText.Text = $"Delay {dlg.DelayNumber} is not an existing firing group; placement stopped";
                break;
            }
            RecalculateChargingSegments(hole, _design.Input);
            UpdateRealCoordinates(hole, _design.Input);
            _design.Pattern.Holes.Add(hole);
            last = hole;
        }
        CommitUndo(before);
        FillSchedule(_design);
        if (last is not null) SelectHole(last);
        RefreshDerivedViews();
        MarkDirty();
        _statusText.Text = $"Placed {n} {dlg.Group} holes along line";
    }

    private void EditSelectedHole()
    {
        if (_selectedHole is null || _design is null) return;
        List<HoleState> before = CaptureHoleStates();
        int previousDelay = _selectedHole.DelayNumber;
        bool wasEmpty = _selectedHole.IsEmpty;
        using HoleEditorForm editor = new(_selectedHole, _design.Input);
        if (editor.ShowDialog(this) != DialogResult.OK) return;
        _selectedHole.IsManual = true;
        // ENG-34: a changed delay number must name an existing firing group; the detonator follows the group.
        string? delayRejected = null;
        int newDelay = _selectedHole.DelayNumber;
        if (_selectedHole.IsEmpty && !wasEmpty)
        {
            // UI-31: a hole turned into a relief hole loses its detonator (as in the schedule).
            DetonatorPlanEngine.TryJoinFiringGroup(_design.Pattern.Holes, _selectedHole, 0);
        }
        else if (newDelay != previousDelay)
        {
            _selectedHole.DelayNumber = previousDelay;
            if (!DetonatorPlanEngine.TryJoinFiringGroup(_design.Pattern.Holes, _selectedHole, newDelay))
                delayRejected = $"Delay {newDelay} is not an existing firing group; detonator unchanged";
        }
        CommitUndo(before);
        RecalculateChargingSegments(_selectedHole, _design.Input);
        UpdateRealCoordinates(_selectedHole, _design.Input);
        FillSchedule(_design);
        SelectHole(_selectedHole);
        RefreshDerivedViews();
        MarkDirty();
        if (delayRejected is not null) _statusText.Text = delayRejected;
    }

    private void DeleteSelectedHole()
    {
        if (_selectedHole is null || _design is null) return;
        BlastHole hole = _selectedHole;
        DialogResult result = MessageBox.Show(
            $"Delete hole {hole.HoleId} ({hole.Group}) from the pattern?",
            "Delete Hole",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (result != DialogResult.Yes) return;

        List<HoleState> before = CaptureHoleStates();
        if (!_design.Pattern.Holes.Remove(hole)) return;
        CommitUndo(before);
        _selectedHole = _design.Pattern.Holes.FirstOrDefault();
        FillSchedule(_design);
        if (_selectedHole is not null) SelectHole(_selectedHole);
        else
        {
            _canvas.SelectHole("");
            _addHoleButton.Enabled = true;
            _editHoleButton.Enabled = false;
            _deleteHoleButton.Enabled = false;
        }
        RefreshDerivedViews();
        MarkDirty();
        _statusText.Text = $"Deleted hole {hole.HoleId}";
    }

    private void RefreshDerivedViews()
    {
        if (_design is null) return;
        DesignEngine.AssignChargeCombinationIds(_design.Pattern.Holes);
        // UI-21: totals, PPV and warnings are recomputed; every other member of the design is kept.
        _design = DesignTotals.Recalculate(_design);
        _canvas.ReplaceDesign(_design);
        _outputPage.LoadDesign(_design, _designStale);
        RefreshComputeState();
        UpdateHoleCountStrip();
        FillChargingSummary(_design);
        FillBlastParameterSchedule(_design);
        FillZoneOutputDetails(_design);
        FillMethodComparison(_design.Input);
        FillDelaySequence(_design);
        FillSummary(_design);
        FillEstimate(_design);
        FillWarnings(_design);
        FillIntelligence();
        UpdateReportPreview(_design);
        UpdateModelTree();
    }

    /// <summary>Section view is off by default and per session: it is a review aid, not part of the design file.</summary>
    private void ToggleSectionView()
    {
        if (_design is null)
        {
            _statusText.Text = "Compute a blast design first, then switch the section view on.";
            return;
        }
        bool enable = !_canvas.SectionViewEnabled;
        if (enable)
        {
            ShowDesignView();
            SetCanvasView(CanvasViewMode.Pattern);
        }
        _canvas.SectionViewEnabled = enable;
    }

    private void OnSectionViewChanged()
    {
        bool on = _canvas.SectionViewEnabled;
        _ribbon.SetCommandChecked(RibbonCommands.SectionView, on);
        _statusText.Text = on
            ? "Section view on: drag the H-H / V-V lines to move the section planes (arrow keys nudge, double-click resets)."
            : "Section view off.";
    }

    private void SetCanvasView(CanvasViewMode mode)
    {
        _canvas.SetViewMode(mode);
        _patternViewButton.Checked = mode == CanvasViewMode.Pattern;
        _delayViewButton.Checked = mode == CanvasViewMode.Delay;
        _chargingViewButton.Checked = mode == CanvasViewMode.Charging;
        _statusText.Text = $"{mode} view";
    }

    private List<HoleState> CaptureHoleStates()
    {
        if (_design is null) return [];
        return _design.Pattern.Holes.Select(HoleState.FromHole).ToList();
    }

    private void CommitUndo(List<HoleState> before)
    {
        // UI-24: an empty list is a valid snapshot (the pattern before its first hole was added).
        if (_design is null) return;
        _undoStack.Push(before);
        _redoStack.Clear();
        UpdateUndoRedoButtons();
    }

    private void UndoHoleEdit()
    {
        if (_design is null || _undoStack.Count == 0) return;
        List<HoleState> current = CaptureHoleStates();
        List<HoleState> previous = _undoStack.Pop();
        _redoStack.Push(current);
        RestoreHoleStates(previous);
        _statusText.Text = "Undo hole edit";
    }

    private void RedoHoleEdit()
    {
        if (_design is null || _redoStack.Count == 0) return;
        List<HoleState> current = CaptureHoleStates();
        List<HoleState> next = _redoStack.Pop();
        _undoStack.Push(current);
        RestoreHoleStates(next);
        _statusText.Text = "Redo hole edit";
    }

    private void RestoreHoleStates(List<HoleState> states)
    {
        if (_design is null) return;
        // UI-24: replace the whole hole list (same list instance, saved order). The saved coordinates were
        // consistent when captured, so they are not recomputed here.
        string? selectedId = _selectedHole?.HoleId;
        List<BlastHole> holes = _design.Pattern.Holes;
        holes.Clear();
        holes.AddRange(states.Select(s => s.ToHole()));
        _selectedHole = selectedId is null
            ? null
            : holes.FirstOrDefault(h => h.HoleId.Equals(selectedId, StringComparison.OrdinalIgnoreCase));
        FillSchedule(_design);
        if (_selectedHole is not null) SelectHole(_selectedHole);
        else
        {
            _canvas.SelectHole("");
            _addHoleButton.Enabled = true;
            _editHoleButton.Enabled = false;
            _deleteHoleButton.Enabled = false;
        }
        RefreshDerivedViews();
        UpdateUndoRedoButtons();
    }

    private static string NextHoleId(IEnumerable<BlastHole> holes, HoleGroupType group)
    {
        string prefix = group switch
        {
            HoleGroupType.Cut => "C",
            HoleGroupType.Empty => "E",
            HoleGroupType.Contour => "P",
            HoleGroupType.Lifter => "L",
            HoleGroupType.Auxiliary => "A",
            _ => "S"
        };
        HashSet<string> existing = holes.Select(h => h.HoleId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int next = holes
            .Where(h => h.HoleId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(h => int.TryParse(h.HoleId[prefix.Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0)
            .DefaultIfEmpty(0)
            .Max() + 1;
        string id;
        do
        {
            id = prefix + next.ToString(CultureInfo.InvariantCulture);
            next++;
        }
        while (existing.Contains(id));
        return id;
    }

    private void ClearUndoRedo()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        _pendingScheduleUndo = null;
        UpdateUndoRedoButtons();
    }

    private void UpdateUndoRedoButtons()
    {
        _undoButton.Enabled = _undoStack.Count > 0;
        _redoButton.Enabled = _redoStack.Count > 0;
    }

    private void MarkDirty()
    {
        if (_suppressDirty) return;
        _isDirty = true;
        UpdateTitle();
    }

    private static void UpdateRealCoordinates(BlastHole hole, DesignInput input)
    {
        // UI-24: one rule for collar, toe and real-world coordinates, shared with the engine
        // (PatternLayoutUtil.AssignGlobalCoordinates), so an edit no longer flattens a contour hole's toe.
        HoleEditing.UpdateCoordinates(input, [hole]);
    }

    private static void RecalculateChargingSegments(BlastHole hole, DesignInput input)
    {
        if (hole.IsEmpty || hole.ChargeKg <= 0)
        {
            hole.BottomChargeKg = 0;
            hole.ColumnChargeKg = 0;
            hole.BottomChargeLength = 0;
            hole.ColumnChargeLength = 0;
            hole.BottomCartridgeCount = 0;
            hole.ColumnCartridgeCount = 0;
            hole.ChargeCombinationId = "";
            return;
        }

        double chargeableLength = Math.Max(0, hole.Length - hole.StemLength);
        double bottomShare = hole.Group switch
        {
            HoleGroupType.Cut => 0.45,
            HoleGroupType.Lifter => 0.55,
            HoleGroupType.Contour => 0.20,
            _ => 0.35
        };
        double bottomKg = hole.ChargeKg * bottomShare;
        double cartridgeMass = input.ExplosiveSnapshot.CartridgeMass > 0
            ? input.ExplosiveSnapshot.CartridgeMass
            : LinearChargeKgPerM(input.ExplosiveSnapshot) * input.ExplosiveSnapshot.CartridgeLength / 1000.0;

        hole.BottomChargeKg = Math.Round(bottomKg, 2);
        hole.ColumnChargeKg = Math.Round(Math.Max(0, hole.ChargeKg - bottomKg), 2);
        hole.BottomChargeLength = Math.Round(chargeableLength * bottomShare, 2);
        hole.ColumnChargeLength = Math.Round(chargeableLength * (1.0 - bottomShare), 2);
        hole.BottomCartridgeCount = cartridgeMass > 0 ? Math.Round(hole.BottomChargeKg / cartridgeMass, 1) : 0;
        hole.ColumnCartridgeCount = cartridgeMass > 0 ? Math.Round(hole.ColumnChargeKg / cartridgeMass, 1) : 0;
    }

    private static double LinearChargeKgPerM(ExplosiveProduct product)
    {
        double d = product.CartridgeDiameter / 1000.0;
        return product.Density * Math.PI * d * d / 4.0;
    }

    private void FillSummary(BlastDesign d)
    {
        _summary.Items.Clear();
        _summary.Items.Add($"Face area: {d.FaceArea:F2} m²");
        _summary.Items.Add($"Excavation volume: {d.ExcavationVolume:F2} m³");
        _summary.Items.Add($"Total holes: {d.TotalHoles}");
        _summary.Items.Add($"Total explosive: {d.TotalExplosiveKg:F1} kg");
        _summary.Items.Add($"Specific charge: {d.SpecificCharge:F2} kg/m³");
        _summary.Items.Add($"Specific drilling: {d.SpecificDrilling:F2} m/m³");
        _summary.Items.Add($"Specific hole: {d.SpecificHole:F3} hole/m³");
        _summary.Items.Add($"Charge concentration: {d.ChargeConcentration:F3} kg/m");
        _summary.Items.Add($"Max charge per delay: {d.MaxChargePerDelayActual:F2} kg");
        _summary.Items.Add($"Estimated PPV: {d.PpvEstimate:F2} mm/s at {d.Input.VibrationDistance:F1} m (limit {d.PpvLimit:F1})");
        _summary.Items.Add($"Design method: {d.Input.BlastDesignMethod}");
        _summary.Items.Add($"Cut method: {d.CutMethodUsed}");
        _summary.Items.Add($"Geology model: {d.GeologyBasis.ProfileName} | {d.GeologyBasis.SourceInputModel}");
        _summary.Items.Add($"Blastability: {d.GeologyBasis.BlastabilityClass} | confidence {d.GeologyBasis.ConfidenceScore:P0}");
        _summary.Items.Add($"Pull/overbreak risk: {d.GeologyBasis.PullRiskClass}/{d.GeologyBasis.OverbreakRiskClass}");
        _summary.Items.Add($"Vulnerable side: {(string.IsNullOrWhiteSpace(d.GeologyBasis.StructuralAdjustment.VulnerableSide) ? "-" : d.GeologyBasis.StructuralAdjustment.VulnerableSide)}");
        _summary.Items.Add($"Structural factors cut/stoping/contour: {d.GeologyBasis.CutChargeCorrectionFactor:F2}/{d.GeologyBasis.StopingChargeCorrectionFactor:F2}/{d.GeologyBasis.ContourChargeCorrectionFactor:F2}");
        _summary.Items.Add($"Contour spacing / round length factors: {d.GeologyBasis.ContourSpacingCorrectionFactor:F2}/{d.GeologyBasis.RoundLengthCorrectionFactor:F2}");
        _summary.Items.Add($"Lookout toe offset: {d.LookoutAngleResult.ToeOffsetM:F3} m | max recommended advance {d.DrillingLengthLimit.MaximumRecommendedAdvance:F2} m");
        _summary.Items.Add($"Recommended cut: {d.CutRecommendation.RecommendedMethod} ({d.CutRecommendation.Score:F0}/100)");
        _summary.Items.Add($"Cut basis: {d.CutRecommendation.Reason}");
        foreach (CutScore score in d.CutRecommendation.Scores.OrderByDescending(s => s.Score))
        {
            _summary.Items.Add($"Cut score - {score.Method}: {score.Score:F0}/100");
        }
        _summary.Items.Add("Canvas coordinate basis: shape local X/Y coordinates, insertion point = 0,0");
        _summary.Items.Add($"Face centre XYZ: {d.Input.FaceCenterX():F3}, {d.Input.FaceCenterY():F3}, {d.Input.FaceCenterZ():F3}");
        if (d.MethodTrace.Count > 0)
        {
            _summary.Items.Add("--- Method trace (every value from a published formula) ---");
            foreach (DesignTraceEntry entry in d.MethodTrace)
            {
                _summary.Items.Add($"{entry.Item}: {entry.Value:0.###} {entry.Unit} | {entry.Formula} | {entry.Source}");
            }
        }
    }

    private void FillEstimate(BlastDesign d)
    {
        _estimate.Items.Clear();
        _estimate.Items.Add($"Excavation volume: {d.ExcavationVolume:F2} m³");
        _estimate.Items.Add($"Total drilling: {d.TotalDrillingMetres:F1} m");
        _estimate.Items.Add($"Total explosive: {d.TotalExplosiveKg:F2} kg");
        _estimate.Items.Add($"Specific drilling: {d.SpecificDrilling:F2} m/m³");
        _estimate.Items.Add($"Specific charge: {d.SpecificCharge:F2} kg/m³");
        _estimate.Items.Add($"Max charge per delay: {d.MaxChargePerDelayActual:F2} kg");
        _estimate.Items.Add($"Estimated PPV: {d.PpvEstimate:F2} mm/s at {d.Input.VibrationDistance:F1} m (K={d.Input.PpvSiteConstantK:F0}, alpha={d.Input.PpvAttenuationAlpha:F2})");
        _estimate.Items.Add(d.IsPpvWithinLimit ? "PPV check: within entered limit" : "PPV check: exceeds entered limit - review charge per delay");
        _estimate.Items.Add($"Explosive: {d.Input.ExplosiveSnapshot.Manufacturer} - {d.Input.ExplosiveSnapshot.ProductName}");
        _estimate.Items.Add($"Detonator system: {d.Input.DetonatorSystem}");
        foreach (IGrouping<HoleGroupType, BlastHole> group in d.Pattern.Holes.GroupBy(h => h.Group).OrderBy(g => g.Key.ToString()))
        {
            _estimate.Items.Add($"{group.Key}: {group.Count()} holes | {group.Sum(h => h.Length):F1} m | {group.Sum(h => h.ChargeKg):F2} kg");
        }
    }

    private void FillChargingSummary(BlastDesign d)
    {
        _chargingGrid.Columns.Clear();
        foreach (string col in new[] { "Group", "Holes", "Drilling_m", "Charge_kg", "BottomCharge_kg", "ColumnCharge_kg", "BottomCart", "ColumnCart", "Avg_kg_per_hole", "Stem_m", "Remarks" }) _chargingGrid.Columns.Add(col, col);
        ApplyFriendlyHeaders(_chargingGrid); // UI-58: friendly headers with units, wrapped, numeric columns right-aligned
        _chargingGrid.Rows.Clear();
        foreach (IGrouping<HoleGroupType, BlastHole> group in d.Pattern.Holes.GroupBy(h => h.Group).OrderBy(g => g.Key.ToString()))
        {
            double charge = group.Sum(h => h.ChargeKg);
            int holes = group.Count();
            _chargingGrid.Rows.Add(
                group.Key,
                holes,
                F(group.Sum(h => h.Length), 1),
                F(charge, 2),
                F(group.Sum(h => h.BottomChargeKg), 2),
                F(group.Sum(h => h.ColumnChargeKg), 2),
                F(group.Sum(h => h.BottomCartridgeCount), 1),
                F(group.Sum(h => h.ColumnCartridgeCount), 1),
                F(charge / Math.Max(1, holes), 2),
                F(group.Average(h => h.StemLength), 2),
                group.Key == HoleGroupType.Contour ? "Check decoupled/smooth blasting charge" : "");
        }
    }

    private void FillZoneOutputDetails(BlastDesign d)
    {
        _zoneOutputGrid.Columns.Clear();
        foreach (string col in new[]
        {
            "Zone",
            "Subsection",
            "Burden_m",
            "Spacing_m",
            "Rows",
            "Holes",
            "DrillingLength_m",
            "Explosive",
            "CartridgeDia_mm",
            "CartridgesPerHole",
            "ChargePerHole_kg",
            "BottomChargePerHole_kg",
            "ColumnChargePerHole_kg",
            "Notes"
        })
        {
            _zoneOutputGrid.Columns.Add(col, col);
        }
        ApplyFriendlyHeaders(_zoneOutputGrid); // UI-58
        _zoneOutputGrid.Rows.Clear();

        GeometryResult geometry = GeometryCalculator.Compute(d.Input);
        List<BlastHole> cut = d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
        List<BlastHole> empty = d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Empty).ToList();
        List<BlastHole> lifters = d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter).ToList();
        List<BlastHole> contours = d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour).ToList();
        List<BlastHole> roofContours = contours.Where(h => h.Y >= geometry.Springline - 0.05).ToList();
        List<BlastHole> wallContours = contours.Where(h => h.Y < geometry.Springline - 0.05).ToList();
        List<BlastHole> stoping = d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Stoping).ToList();

        double cutCentreY = geometry.IsShaft ? geometry.Height / 2.0 : geometry.Height * 0.46;
        double cutBurden = cut.Count > 0 ? cut.Average(h => Math.Sqrt(h.X * h.X + Math.Pow(h.Y - cutCentreY, 2))) : 0;
        double cutSquare = cut.Count > 1 ? Math.Max(cut.Max(h => h.X) - cut.Min(h => h.X), cut.Max(h => h.Y) - cut.Min(h => h.Y)) : 0;
        foreach (CutStageSummary stage in DesignEngine.SummarizeCutStages(d))
        {
            AddCutStageOutput(d, stage);
        }
        AddZoneOutput(d, "Cut holes", "Cut square / burn core", cut, cutBurden, cutSquare, 1, $"Empty holes: {empty.Count}; method: {d.CutMethodUsed}");
        AddZoneOutput(d, "Cut holes", "Empty / relief holes", empty, 0, AverageNearestSpacing(empty), 1, $"Empty hole diameter {d.Input.EmptyHoleDiameter:F0} mm");
        AddZoneOutput(d, "Lifters", "Bottom row", lifters, 0, AverageNearestSpacing(lifters), CountDistinctRounded(lifters.Select(h => h.Y), 0.25), "Bottom charge should be checked for invert control.");
        AddZoneOutput(d, "Contour", "Roof contour", roofContours, 0, AverageNearestSpacing(roofContours), CountDistinctRounded(roofContours.Select(h => h.Y), 0.25), "Smooth blasting / perimeter-control row.");
        AddZoneOutput(d, "Contour", "Wall contour", wallContours, 0, AverageNearestSpacing(wallContours), CountDistinctRounded(wallContours.Select(h => h.X), 0.25), "Check wall overbreak sensitivity and foliation.");
        AddZoneOutput(d, "Stoping", "Vertical rows", stoping, AverageNearestSpacing(stoping), AverageAxisSpacing(stoping, byY: true), CountDistinctRounded(stoping.Select(h => h.X), 0.35), "Production holes grouped by approximate columns.");
        AddZoneOutput(d, "Stoping", "Horizontal rows", stoping, AverageNearestSpacing(stoping), AverageAxisSpacing(stoping, byY: false), CountDistinctRounded(stoping.Select(h => h.Y), 0.35), "Production holes grouped by approximate rows.");
    }

    private void AddCutStageOutput(BlastDesign d, CutStageSummary stage)
    {
        double cartridgeMass = d.Input.ExplosiveSnapshot.CartridgeMass > 0
            ? d.Input.ExplosiveSnapshot.CartridgeMass
            : EstimateCartridgeMass(d.Input.ExplosiveSnapshot);
        double cartridgeCount = stage.AverageChargeKg > 0 && cartridgeMass > 0 ? stage.AverageChargeKg / cartridgeMass : 0;
        _zoneOutputGrid.Rows.Add(
            "Cut design",
            stage.StageName,
            stage.BurdenM > 0 ? F(stage.BurdenM, 2) : "-",
            stage.AverageSpacingM > 0 ? F(stage.AverageSpacingM, 2) : "-",
            stage.DelayNumber > 0 ? $"D{stage.DelayNumber}" : "Relief",
            stage.HoleCount,
            stage.AverageLengthM > 0 ? F(stage.AverageLengthM, 2) : "-",
            d.Input.ExplosiveSnapshot.ProductName,
            stage.AverageDiameterMm > 0 ? F(stage.AverageDiameterMm, 0) : "-",
            cartridgeCount > 0 ? F(cartridgeCount, 1) : "-",
            stage.AverageChargeKg > 0 ? F(stage.AverageChargeKg, 2) : "-",
            "-",
            "-",
            $"{stage.Notes}; side/span {F(stage.SideLengthM, 2)} m; total charge {F(stage.TotalChargeKg, 2)} kg");
    }

    private void AddZoneOutput(BlastDesign d, string zone, string subsection, IReadOnlyList<BlastHole> holes, double burden, double spacing, int rows, string notes)
    {
        double chargePerHole = holes.Count > 0 ? holes.Average(h => h.ChargeKg) : 0;
        double bottomChargePerHole = holes.Count > 0 ? holes.Average(h => h.BottomChargeKg) : 0;
        double columnChargePerHole = holes.Count > 0 ? holes.Average(h => h.ColumnChargeKg) : 0;
        double drillingLength = holes.Count > 0 ? holes.Average(h => h.Length) : 0;
        double cartridgeMass = d.Input.ExplosiveSnapshot.CartridgeMass > 0
            ? d.Input.ExplosiveSnapshot.CartridgeMass
            : EstimateCartridgeMass(d.Input.ExplosiveSnapshot);
        double cartridgeCount = chargePerHole > 0 && cartridgeMass > 0 ? chargePerHole / cartridgeMass : 0;
        _zoneOutputGrid.Rows.Add(
            zone,
            subsection,
            burden > 0 ? F(burden, 2) : "-",
            spacing > 0 ? F(spacing, 2) : "-",
            Math.Max(0, rows),
            holes.Count,
            drillingLength > 0 ? F(drillingLength, 2) : "-",
            d.Input.ExplosiveSnapshot.ProductName,
            d.Input.ExplosiveSnapshot.CartridgeDiameter > 0 ? F(d.Input.ExplosiveSnapshot.CartridgeDiameter, 0) : "-",
            cartridgeCount > 0 ? F(cartridgeCount, 1) : "-",
            chargePerHole > 0 ? F(chargePerHole, 2) : "-",
            bottomChargePerHole > 0 ? F(bottomChargePerHole, 2) : "-",
            columnChargePerHole > 0 ? F(columnChargePerHole, 2) : "-",
            notes);
    }

    private static double EstimateCartridgeMass(ExplosiveProduct product)
    {
        if (product.Density <= 0 || product.CartridgeDiameter <= 0 || product.CartridgeLength <= 0) return 0;
        double diameter = product.CartridgeDiameter / 1000.0;
        double length = product.CartridgeLength / 1000.0;
        return product.Density * Math.PI * diameter * diameter / 4.0 * length;
    }

    private static double AverageNearestSpacing(IReadOnlyList<BlastHole> holes)
    {
        if (holes.Count < 2) return 0;
        List<double> nearest = [];
        for (int i = 0; i < holes.Count; i++)
        {
            double best = double.MaxValue;
            for (int j = 0; j < holes.Count; j++)
            {
                if (i == j) continue;
                double dx = holes[i].X - holes[j].X;
                double dy = holes[i].Y - holes[j].Y;
                best = Math.Min(best, Math.Sqrt(dx * dx + dy * dy));
            }
            if (best < double.MaxValue) nearest.Add(best);
        }
        return nearest.Count > 0 ? nearest.Average() : 0;
    }

    private static double AverageAxisSpacing(IReadOnlyList<BlastHole> holes, bool byY)
    {
        List<double> values = holes.Select(h => byY ? h.Y : h.X).OrderBy(v => v).ToList();
        if (values.Count < 2) return 0;
        List<double> deltas = [];
        for (int i = 1; i < values.Count; i++)
        {
            double delta = Math.Abs(values[i] - values[i - 1]);
            if (delta > 0.05) deltas.Add(delta);
        }
        return deltas.Count > 0 ? deltas.Average() : 0;
    }

    private static int CountDistinctRounded(IEnumerable<double> values, double tolerance)
    {
        List<double> distinct = [];
        foreach (double value in values.OrderBy(v => v))
        {
            if (distinct.Count == 0 || Math.Abs(value - distinct[^1]) > tolerance) distinct.Add(value);
        }
        return distinct.Count;
    }

    private void FillMethodComparison(DesignInput baseInput)
    {
        _methodComparisonGrid.Columns.Clear();
        foreach (string col in new[]
        {
            "Use",
            "Method",
            "Supported_Cuts",
            "Cut_Used",
            "Holes",
            "Drilling_m",
            "Explosive_kg",
            "SpecificCharge_kg_m3",
            "SpecificDrilling_m_m3",
            "MaxDelayCharge_kg",
            "PPV_mm_s",
            "Warnings",
            "Status"
        })
        {
            _methodComparisonGrid.Columns.Add(col, col);
        }
        ApplyFriendlyHeaders(_methodComparisonGrid); // UI-58
        _methodComparisonGrid.Rows.Clear();

        foreach (BlastDesignMethodInfo info in BlastDesignMethodCatalog.All)
        {
            try
            {
                DesignInput methodInput = ReadInput();
                methodInput.BlastDesignMethod = info.Method;
                BlastDesign design = DesignEngine.Calculate(methodInput);
                string unsupported = BlastDesignMethodCatalog.SupportsCut(info.Method, methodInput.CutMethod)
                    ? "OK"
                    : $"Review cut compatibility: {BlastDesignMethodCatalog.SupportedCutsText(info.Method)}";
                int row = _methodComparisonGrid.Rows.Add(
                    info.Method == baseInput.BlastDesignMethod ? "Current" : "",
                    info.DisplayName,
                    info.SupportedCutsText,
                    BlastDesignMethodCatalog.DisplayCut(design.CutMethodUsed),
                    design.TotalHoles,
                    F(design.TotalDrillingMetres, 1),
                    F(design.TotalExplosiveKg, 2),
                    F(design.SpecificCharge, 2),
                    F(design.SpecificDrilling, 2),
                    F(design.MaxChargePerDelayActual, 2),
                    F(design.PpvEstimate, 2),
                    design.Warnings.Count,
                    unsupported);
                _methodComparisonGrid.Rows[row].Tag = design;
                if (info.Method == baseInput.BlastDesignMethod)
                {
                    _methodComparisonGrid.Rows[row].DefaultCellStyle.BackColor = Color.FromArgb(226, 242, 229);
                }
                if (design.Warnings.Any(w => w.Severity == WarningSeverity.Error))
                {
                    _methodComparisonGrid.Rows[row].DefaultCellStyle.ForeColor = Color.DarkRed;
                }
            }
            catch (Exception ex)
            {
                _methodComparisonGrid.Rows.Add(
                    info.Method == baseInput.BlastDesignMethod ? "Current" : "",
                    info.DisplayName,
                    info.SupportedCutsText,
                    "-",
                    "-",
                    "-",
                    "-",
                    "-",
                    "-",
                    "-",
                    "-",
                    "-",
                    $"Not computed: {ex.Message}");
            }
        }
    }

    private void ExportMethodComparisonCsv()
    {
        DesignInput input = ReadInput();
        ValidationResult validation = DesignEngine.Validate(input);
        if (!validation.IsValid)
        {
            ShowRequiredInputWorkflowPrompt(validation);
            return;
        }

        FillMethodComparison(input);
        if (!ExportService.TryPickSavePath(this, "Design method comparison CSV (*.csv)|*.csv",
                SafeFileName($"{Str("ProjectName", input.ProjectName)}_{Str("Chainage", input.Chainage)}_method_comparison_{DateTime.Now:yyyyMMdd}") + ".csv", out string path)) return;

        List<string> lines = [];
        lines.Add(string.Join(",", _methodComparisonGrid.Columns.Cast<DataGridViewColumn>().Select(c => Csv(c.Name)))); // UI-58: CSV keeps the machine column names
        foreach (DataGridViewRow row in _methodComparisonGrid.Rows)
        {
            if (row.IsNewRow) continue;
            lines.Add(string.Join(",", _methodComparisonGrid.Columns.Cast<DataGridViewColumn>().Select(c => Csv(Convert.ToString(row.Cells[c.Index].Value, CultureInfo.InvariantCulture) ?? ""))));
        }
        File.WriteAllText(path, OutputStamp.WithCsvTrailer(string.Join(Environment.NewLine, lines) + Environment.NewLine, _design), System.Text.Encoding.UTF8);
        _statusText.Text = $"Exported method comparison CSV: {Path.GetFileName(path)}";
    }

    private static string Csv(string value)
    {
        bool quote = value.Contains(',') || value.Contains('"') || value.Contains('\r') || value.Contains('\n');
        value = value.Replace("\"", "\"\"");
        return quote ? $"\"{value}\"" : value;
    }

    private void FillDelaySequence(BlastDesign d)
    {
        _delayGrid.Columns.Clear();
        foreach (string col in new[]
        {
            "Seq",
            "Delay",
            "Time_ms",
            "Interval_ms",
            "Detonator",
            "Hole_Count",
            "Charge_kg",
            "PPV_mm_s",
            "Groups",
            "Hole_IDs",
            "Max_Charge_OK",
            "PPV_OK",
            "Sequence_Check",
            "Status",
            "Action"
        })
        {
            _delayGrid.Columns.Add(col, col);
        }
        ApplyFriendlyHeaders(_delayGrid); // UI-58
        _delayGrid.Rows.Clear();
        IReadOnlyList<DelayReviewRow> delayRows = DelayReviewCsvExporter.BuildRows(d);
        for (int index = 0; index < delayRows.Count; index++)
        {
            DelayReviewRow review = delayRows[index];
            string status = review.MaxChargeOk && review.PpvOk ? "OK" :
                !review.MaxChargeOk && !review.PpvOk ? "Charge and PPV warning" :
                !review.MaxChargeOk ? "Charge warning" :
                "PPV warning";
            int rowIndex = _delayGrid.Rows.Add(
                review.Sequence,
                review.DelayNumber > 0 ? $"D{review.DelayNumber}" : "Relief",
                F(review.TimeMs, 1),
                F(review.IntervalMs, 1),
                review.DetonatorLabel,
                review.HoleCount,
                F(review.ChargeKg, 2),
                F(review.PpvMmPerSecond, 2),
                review.Groups,
                review.HoleIds,
                review.MaxChargeOk ? "Yes" : "No",
                review.PpvOk ? "Yes" : "No",
                review.SequenceCheck,
                status,
                review.Action);
            DataGridViewRow row = _delayGrid.Rows[rowIndex];
            bool sequenceOk = string.Equals(review.SequenceCheck, "OK", StringComparison.OrdinalIgnoreCase);
            bool mixedZones = review.Groups.Contains('/') || review.Groups.Contains(',');
            if (!review.MaxChargeOk || !review.PpvOk || !sequenceOk)
            {
                row.DefaultCellStyle.BackColor = !review.PpvOk || !sequenceOk ? Color.FromArgb(255, 232, 232) : Color.FromArgb(255, 244, 205);
                row.DefaultCellStyle.ForeColor = Color.FromArgb(90, 38, 25);
            }
            else if (mixedZones)
            {
                row.DefaultCellStyle.BackColor = Color.FromArgb(235, 243, 255);
                row.DefaultCellStyle.ForeColor = Color.FromArgb(30, 65, 95);
            }
        }
    }

    private void HighlightSelectedDelay()
    {
        if (!_delayGrid.Columns.Contains("Time_ms"))
        {
            _canvas.HighlightDelay(null);
            return;
        }
        object? value = _delayGrid.CurrentRow?.Cells["Time_ms"].Value;
        _canvas.HighlightDelay(value is not null && double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
            NumberStyles.Float, CultureInfo.InvariantCulture, out double time) ? time : null);
    }


    private void FillConstructionSchedule()
    {
        _constructionGrid.Columns.Clear();
        foreach (string col in new[] { "No", "Type", "Geometry_m", "Length_or_Radius_m", "Notes" }) _constructionGrid.Columns.Add(col, col);
        ApplyFriendlyHeaders(_constructionGrid); // UI-58
        _constructionGrid.Rows.Clear();
        List<ConstructionEntity> entities = _canvas.GetConstructionEntities();
        for (int i = 0; i < entities.Count; i++)
        {
            ConstructionEntity entity = entities[i];
            _constructionGrid.Rows.Add(
                i + 1,
                entity.Type,
                FormatConstructionPoints(entity),
                F(ConstructionMetric(entity), 3),
                ConstructionMetricLabel(entity));
        }
    }

    private static string FormatConstructionPoints(ConstructionEntity entity) =>
        string.Join("; ", entity.Points.Select(p => $"({p.X:F3}, {p.Y:F3})"));

    private static string ConstructionMetricLabel(ConstructionEntity entity) => entity.Type switch
    {
        ConstructionEntityType.Circle => "Radius from centre to second point",
        ConstructionEntityType.Curve => "Approximate curve length",
        _ => "Line length"
    };

    private static double ConstructionMetric(ConstructionEntity entity)
    {
        if (entity.Points.Count < 2) return 0;
        ConstructionPoint p0 = entity.Points[0];
        ConstructionPoint p1 = entity.Points[1];
        if (entity.Type is ConstructionEntityType.Line or ConstructionEntityType.Circle)
        {
            return Distance(p0, p1);
        }

        if (entity.Type == ConstructionEntityType.Curve && entity.Points.Count >= 3)
        {
            ConstructionPoint p2 = entity.Points[2];
            double length = 0;
            double previousX = p0.X;
            double previousY = p0.Y;
            for (int i = 1; i <= 32; i++)
            {
                double t = i / 32.0;
                double x = CubicBezier(p0.X, p1.X, p1.X, p2.X, t);
                double y = CubicBezier(p0.Y, p1.Y, p1.Y, p2.Y, t);
                length += Math.Sqrt(Math.Pow(x - previousX, 2) + Math.Pow(y - previousY, 2));
                previousX = x;
                previousY = y;
            }
            return length;
        }

        return 0;
    }

    private static double Distance(ConstructionPoint a, ConstructionPoint b) =>
        Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));

    private static double CubicBezier(double a, double b, double c, double d, double t)
    {
        double u = 1.0 - t;
        return u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d;
    }

    private void FillWarnings(BlastDesign d)
    {
        ClearWarningsGrid();
        _warnings.Columns.Add("Code", "Code");
        _warnings.Columns.Add("Severity", "Severity");
        _warnings.Columns.Add("Message", "Engineering check");
        _warnings.Columns.Add("Action", "Recommended action");
        _warnings.Columns.Add("Fix", "Where to fix (double-click)");
        _warnings.Columns["Code"]!.FillWeight = 10;
        _warnings.Columns["Severity"]!.FillWeight = 14;
        _warnings.Columns["Message"]!.FillWeight = 40;
        _warnings.Columns["Action"]!.FillWeight = 40;
        _warnings.Columns["Fix"]!.FillWeight = 30;

        foreach (DesignWarning warning in d.Warnings.OrderByDescending(w => w.Severity).ThenBy(w => w.Code))
        {
            int rowIndex = _warnings.Rows.Add(warning.Code, warning.Severity.ToString(), warning.Message, warning.Recommendation, warning.FixText());
            DataGridViewRow row = _warnings.Rows[rowIndex];
            row.Tag = warning.FixPhase();
            row.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            row.DefaultCellStyle.BackColor = warning.Severity switch
            {
                WarningSeverity.Error => Color.FromArgb(255, 235, 232),
                WarningSeverity.Warning => Color.FromArgb(255, 248, 226),
                _ => Color.White
            };
        }

        _warnings.AutoResizeRows(DataGridViewAutoSizeRowsMode.AllCells);
        SetWarningsTabCount(d.Warnings.Count);
    }

    private void ClearWarningsGrid()
    {
        _warnings.Rows.Clear();
        _warnings.Columns.Clear();
        SetWarningsTabCount(0);
    }

    /// <summary>UI-41: "Warnings (n)" while the current design has warnings, plain "Warnings" otherwise.</summary>
    private void SetWarningsTabCount(int count)
    {
        if (_warningsTab is not null) _warningsTab.Text = count > 0 ? $"Warnings ({count})" : "Warnings";
        _warningCount = count;
        _ribbon.SetStepStates(_ribbon.Steps with { WarningCount = count });
    }

    private void FillIntelligence()
    {
        List<LearningRecord> records = BuildLearningRecords();
        List<CalibrationSuggestion> previous = _calibrationSuggestions.ToList();
        _calibrationSuggestions.Clear();
        _calibrationSuggestions.AddRange(MergeCalibrationReviewState(CalibrationSuggestionEngine.Suggest(records, _projectSettings), previous));
        _learningDashboard.LoadRecords(records);
        _intelligence.Items.Clear();
        _intelligence.Items.Add("Decision-support only. Final design decisions require engineer review and approval.");
        _intelligence.Items.Add("V1 uses verified local project field results for transparent calibration suggestions.");
        _intelligence.Items.Add("Later versions can export anonymized contribution packages for a shared Nepal blast database.");
        _intelligence.Items.Add("Future model packs will be versioned, documented, and engineer-approved before use.");
        _intelligence.Items.Add("No model update is applied silently.");
        _intelligence.Items.Add($"Verified/local learning records: {records.Count}");
        _intelligence.Items.Add($"Unbound results (not tied to a design, left out of calibration): {_unboundResultCount}");
        int notProduction = records.Count(r => r.Result.RecordType != RecordType.Production);
        if (notProduction > 0) _intelligence.Items.Add($"Trial or excluded results (left out of calibration): {notProduction}");
        if (!_projectSettings.EnableLocalLearning) _intelligence.Items.Add("Local learning is switched off in Project Settings: no calibration suggestions are made.");
        foreach (IGrouping<DataQualityGrade, LearningRecord> group in records.GroupBy(r => DataQualityChecker.Score(r.Result, r.Features)).OrderBy(g => g.Key.ToString()))
        {
            _intelligence.Items.Add($"Data quality {group.Key}: {group.Count()} records");
        }
        foreach (LearningRecord record in records.OrderByDescending(r => r.Result.BlastDate).Take(6))
        {
            _intelligence.Items.Add($"Quality note {record.Result.Chainage}: {DataQualityChecker.Explain(record.Result, record.Features)}");
        }
        foreach (PullEfficiencySummary summary in FieldResultAnalyzer.PullEfficiencyByRockClass(records))
        {
            _intelligence.Items.Add($"Pull efficiency {summary.GroupName}: {summary.AveragePullEfficiency:P0} from {summary.Count} records, quality {summary.Quality}");
        }
        foreach (OverbreakSummary summary in FieldResultAnalyzer.OverbreakByGeology(records))
        {
            _intelligence.Items.Add($"Overbreak {summary.GroupName}: {summary.AverageOverbreak:F2} m from {summary.Count} records, quality {summary.Quality}");
        }
        foreach (CycleTimeSummary summary in FieldResultAnalyzer.CycleTimeByEquipment(records))
        {
            _intelligence.Items.Add($"Cycle time {summary.GroupName}: {summary.AverageCycleTimeHours:F1} h from {summary.Count} records, quality {summary.Quality}");
        }
        List<FieldResult> cycleResults = _fieldResults.Where(r => r.TotalCycleTimeHours > 0).ToList();
        if (cycleResults.Count > 0)
        {
            _intelligence.Items.Add($"Average recorded cycle time: {cycleResults.Average(r => r.TotalCycleTimeHours):F1} h from {cycleResults.Count} records");
        }
        List<FieldResult> deviationResults = _fieldResults.Where(r => r.AverageHoleDeviation > 0).ToList();
        if (deviationResults.Count > 0)
        {
            _intelligence.Items.Add($"Average recorded hole deviation: {deviationResults.Average(r => r.AverageHoleDeviation):F2} from {deviationResults.Count} records");
        }
        _intelligence.Items.Add($"Calibration suggestions pending: {_calibrationSuggestions.Count}");
        foreach (CalibrationSuggestion suggestion in _calibrationSuggestions)
        {
            _intelligence.Items.Add($"{suggestion.ParameterName}: {suggestion.CurrentValue:F2} -> {suggestion.SuggestedValue:F2} ({suggestion.ConfidenceLevel})");
        }
        FillCalibrationGrid();
        FillLearningQualityGrid(records);
    }

    private void FillCalibrationGrid()
    {
        _calibrationGrid.Columns.Clear();
        foreach (string col in new[] { "Parameter", "Current", "Suggested", "Confidence", "Rounds", "Status", "ReviewedBy", "ReviewDate", "Note", "Reason" }) _calibrationGrid.Columns.Add(col, col);
        _calibrationGrid.Rows.Clear();
        foreach (CalibrationSuggestion suggestion in _calibrationSuggestions)
        {
            int row = _calibrationGrid.Rows.Add(
                suggestion.ParameterName,
                F(suggestion.CurrentValue, 2),
                F(suggestion.SuggestedValue, 2),
                suggestion.ConfidenceLevel,
                suggestion.BasedOnRoundCount,
                suggestion.ApprovalStatus,
                suggestion.ApprovedBy,
                suggestion.ApprovalDate?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "",
                suggestion.ApprovalNote,
                suggestion.Reason);
            _calibrationGrid.Rows[row].Tag = suggestion;
        }
    }

    private void FillLearningQualityGrid(IReadOnlyList<LearningRecord> records)
    {
        _learningQualityGrid.Columns.Clear();
        foreach (string col in new[]
        {
            "Chainage",
            "Date",
            "Quality",
            "Used",
            "MissingItems",
            "Explanation",
            "PlannedAdvance_m",
            "ActualAdvance_m",
            "PullEfficiency",
            "Overbreak_m",
            "RockClass",
            "Cut",
            "Equipment"
        })
        {
            _learningQualityGrid.Columns.Add(col, col);
        }
        _learningQualityGrid.Rows.Clear();

        foreach (LearningRecord record in records.OrderByDescending(r => r.Result.BlastDate))
        {
            DataQualityGrade quality = DataQualityChecker.Score(record.Result, record.Features);
            List<string> missing = DataQualityChecker.MissingItems(record.Result, record.Features);
            double planned = record.Result.PlannedAdvance > 0 ? record.Result.PlannedAdvance : record.Features.PlannedAdvance;
            double pull = record.Result.PullEfficiency > 0 ? record.Result.PullEfficiency : record.Result.ActualAdvance / Math.Max(0.01, planned);
            int row = _learningQualityGrid.Rows.Add(
                string.IsNullOrWhiteSpace(record.Result.Chainage) ? _input.Chainage : record.Result.Chainage,
                record.Result.BlastDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                quality,
                quality is DataQualityGrade.A or DataQualityGrade.B or DataQualityGrade.C ? "Yes" : "No",
                missing.Count == 0 ? "-" : string.Join("; ", missing),
                DataQualityChecker.Explain(record.Result, record.Features),
                F(planned, 2),
                F(record.Result.ActualAdvance, 2),
                pull.ToString("P0", CultureInfo.InvariantCulture),
                F(record.Result.MeasuredOverbreak, 2),
                LearningRockClass(record.Features),
                record.Features.CutMethod,
                record.Features.DrillingEquipment);
            _learningQualityGrid.Rows[row].DefaultCellStyle.BackColor = quality switch
            {
                DataQualityGrade.A => Color.FromArgb(226, 242, 229),
                DataQualityGrade.B => Color.FromArgb(235, 243, 255),
                DataQualityGrade.C => Color.FromArgb(255, 248, 220),
                DataQualityGrade.D => Color.FromArgb(255, 238, 214),
                DataQualityGrade.X => Color.FromArgb(255, 232, 232),
                _ => Color.White
            };
        }
    }

    private void ExportLearningQualityCsv()
    {
        if (_design is null)
        {
            MessageBox.Show("Compute a blast design before exporting the learning quality audit.", "Learning Quality", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (_fieldResults.Count == 0)
        {
            MessageBox.Show("No field results are available for the learning quality audit.", "Learning Quality", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!ExportService.TryPickSavePath(this, "Learning quality CSV (*.csv)|*.csv",
                SafeFileName($"{Str("ProjectName", _input.ProjectName)}_learning_quality_{DateTime.Now:yyyyMMdd}") + ".csv", out string path)) return;

        LearningQualityCsvExporter.Write(path, _design, _fieldResults);
        _statusText.Text = $"Exported learning quality audit: {Path.GetFileName(path)}";
    }

    private static string LearningRockClass(LearningFeatureSnapshot features)
    {
        if (features.QValue > 0) return features.QValue switch { < 1 => "Q < 1", < 4 => "Q 1-4", < 10 => "Q 4-10", _ => "Q > 10" };
        return features.RMR switch { < 40 => "RMR < 40", < 60 => "RMR 40-60", _ => "RMR > 60" };
    }

    private void SetSelectedCalibrationStatus(ApprovalStatus status)
    {
        if (_calibrationGrid.SelectedRows.Count == 0) return;
        if (_calibrationGrid.SelectedRows[0].Tag is not CalibrationSuggestion suggestion) return;

        string boilerplate = status switch
        {
            ApprovalStatus.Approved => "Engineer approved for consideration in future calibration. Constants are not modified automatically.",
            ApprovalStatus.Rejected => "Engineer rejected this calibration suggestion.",
            ApprovalStatus.Deferred => "Engineer deferred pending more verified field records.",
            _ => suggestion.ApprovalNote
        };

        // FABLE5 P9 item 3: reject/defer decisions capture an engineer-entered comment, not only
        // a fixed boilerplate note (approve keeps the boilerplate - never auto-applied regardless).
        string note = boilerplate;
        if (status is ApprovalStatus.Rejected or ApprovalStatus.Deferred)
        {
            string? comment = PromptForCalibrationComment(status);
            if (comment is null) return; // engineer cancelled the decision
            if (comment.Length > 0) note = $"{boilerplate} Comment: {comment}";
        }

        suggestion.ApprovalStatus = status;
        suggestion.ApprovedBy = Environment.UserName;
        suggestion.ApprovalDate = DateTime.Now;
        suggestion.ApprovalNote = note;
        FillCalibrationGrid();
        MarkDirty();
        _statusText.Text = $"Calibration suggestion {status}: {suggestion.ParameterName}";
    }

    private string? PromptForCalibrationComment(ApprovalStatus status)
    {
        using Form prompt = new()
        {
            Text = $"{status} - engineer comment (optional)", Size = new Size(420, 190),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent,
            Font = new Font("Segoe UI", 9f),
        };
        prompt.Controls.Add(new Label { Text = "Reason / comment (optional):", Location = new Point(10, 12), Size = new Size(220, 18) });
        TextBox commentBox = new() { Location = new Point(10, 32), Size = new Size(385, 80), Multiline = true, ScrollBars = ScrollBars.Vertical };
        prompt.Controls.Add(commentBox);
        Button okBtn = new() { Text = status.ToString(), DialogResult = DialogResult.OK, Location = new Point(220, 122), Size = new Size(90, 26) };
        Button cancelBtn = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(316, 122), Size = new Size(80, 26) };
        prompt.Controls.AddRange([okBtn, cancelBtn]);
        prompt.AcceptButton = okBtn;
        prompt.CancelButton = cancelBtn;
        prompt.AutoScaleMode = AutoScaleMode.Dpi; // UI-58: 96-dpi layout, scaled to the screen (set after the controls)
        prompt.AutoScaleDimensions = new SizeF(96F, 96F);
        return prompt.ShowDialog(this) == DialogResult.OK ? commentBox.Text.Trim() : null;
    }

    private static List<CalibrationSuggestion> MergeCalibrationReviewState(IEnumerable<CalibrationSuggestion> generated, IEnumerable<CalibrationSuggestion> previous)
    {
        Dictionary<string, CalibrationSuggestion> reviewed = previous
            .Where(s => s.ApprovalStatus != ApprovalStatus.PendingReview || !string.IsNullOrWhiteSpace(s.ApprovedBy) || !string.IsNullOrWhiteSpace(s.ApprovalNote))
            .ToDictionary(CalibrationKey, s => s, StringComparer.OrdinalIgnoreCase);

        List<CalibrationSuggestion> merged = [];
        foreach (CalibrationSuggestion suggestion in generated)
        {
            if (reviewed.TryGetValue(CalibrationKey(suggestion), out CalibrationSuggestion? existing))
            {
                suggestion.ApprovalStatus = existing.ApprovalStatus;
                suggestion.ApprovedBy = existing.ApprovedBy;
                suggestion.ApprovalDate = existing.ApprovalDate;
                suggestion.ApprovalNote = existing.ApprovalNote;
            }
            merged.Add(suggestion);
        }

        foreach (CalibrationSuggestion existing in reviewed.Values)
        {
            if (merged.All(s => !CalibrationKey(s).Equals(CalibrationKey(existing), StringComparison.OrdinalIgnoreCase)))
            {
                merged.Add(existing);
            }
        }
        return merged;
    }

    private static string CalibrationKey(CalibrationSuggestion suggestion) =>
        $"{suggestion.ProjectId}|{suggestion.TunnelId}|{suggestion.ParameterName}|{suggestion.CurrentValue:F3}|{suggestion.SuggestedValue:F3}";

    private void ExportLearningDataset()
    {
        List<LearningRecord> records = BuildLearningRecords();
        if (!LearningContributionExporter.TryBuildPackage(records, _projectSettings, out LearningContributionPackage? package, out string refusal) || package is null)
        {
            MessageBox.Show(this, refusal, "Learning Export", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!ExportService.TryPickSavePath(this, "Learning contribution package (*.nbdlearning.json)|*.nbdlearning.json|JSON (*.json)|*.json",
                SafeFileName($"{Str("ProjectName", _input.ProjectName)}_learning_{DateTime.Now:yyyyMMdd}") + ".nbdlearning.json", out string path)) return;
        try
        {
            File.WriteAllText(path, LearningContributionExporter.ToJson(package)); // ToJson stamps the checksum last
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Could not write learning package:\n{path}\n\n{ex.Message}", "Learning Export",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        _statusText.Text = $"Exported anonymized learning package: {package.Records.Count} records";
        MessageBox.Show($"Exported anonymized learning package.\nRecords: {package.Records.Count}\nDataset: {package.DatasetId}\nChecksum: {package.ChecksumSha256}", "Learning Export", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ExportSamples()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "Samples");
        SampleExporter.ExportSamples(dir, DesignEngine.Calculate);
        MessageBox.Show($"Sample DXF/CSV/HTML exports written to:\n{dir}", "Export Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static string SafeFileName(string value)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
        return value.Replace(' ', '_');
    }

    private static string F(double value, int digits = 3) =>
        value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    /// <summary>
    /// UI-24: one undo step is a copy of the whole hole list, order included, so undo and redo also
    /// bring back holes that were added or deleted. Each entry is a full copy of a hole (every property,
    /// including the detonator series, interval number and label), never a reference to the live hole.
    /// </summary>
    private sealed record HoleState(BlastHole Hole)
    {
        private static readonly System.Reflection.PropertyInfo[] CopiedProperties = typeof(BlastHole)
            .GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Where(p => p.CanRead && p.CanWrite)
            .ToArray();

        public string HoleId => Hole.HoleId;

        public static HoleState FromHole(BlastHole hole) => new(Copy(hole));

        /// <summary>A new live hole holding the saved values. The saved copy stays untouched, so redo still works.</summary>
        public BlastHole ToHole() => Copy(Hole);

        private static BlastHole Copy(BlastHole source)
        {
            BlastHole copy = new();
            foreach (System.Reflection.PropertyInfo p in CopiedProperties) p.SetValue(copy, p.GetValue(source));
            return copy;
        }
    }

    private sealed class FieldResultListItem
    {
        public FieldResult Result { get; }
        public DataQualityGrade Quality { get; }

        public FieldResultListItem(FieldResult result, DataQualityGrade quality)
        {
            Result = result;
            Quality = quality;
        }

        public override string ToString()
        {
            string cycle = Result.TotalCycleTimeHours > 0 ? $" | cycle {Result.TotalCycleTimeHours:F1} h" : "";
            string shift = string.IsNullOrWhiteSpace(Result.Shift) ? "" : $" | {Result.Shift}";
            string kind = (Result.RecordType == RecordType.Production ? "" : $" | {Result.RecordType}") + (string.IsNullOrEmpty(Result.DesignSnapshotId) ? " | unbound" : "");
            return $"{Result.BlastDate:yyyy-MM-dd} | {Result.Chainage}{shift} | advance {Result.ActualAdvance:F2} m | pull {Result.PullEfficiency:P0} | overbreak {Result.MeasuredOverbreak:F2} m{cycle} | quality {Quality}{kind} | verified by {Result.VerifiedBy}";
        }
    }
}
