using System.Drawing.Drawing2D;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

internal sealed class RibbonShellControl : UserControl
{
    private readonly FlowLayoutPanel _quickAccess = new();
    private readonly FlowLayoutPanel _tabStrip = new();
    private readonly FlowLayoutPanel _groupStrip = new();
    private readonly Dictionary<string, Button> _tabButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Button> _visibleCommandButtons = [];
    private readonly ToolTip _toolTips = new() { InitialDelay = 350, ReshowDelay = 100, AutoPopDelay = 5000 };
    private readonly List<RibbonTabSpec> _tabs;
    private string _selectedTab = "Section";
    private bool _hasHoleSelection;
    private readonly HashSet<string> _checkedCommands = [];
    private StepStates _steps = new(false, false, false, false, false, 0);
    internal StepStates Steps => _steps;

    /// <summary>UI-45: completion state of the six step tabs, drawn as a mark in each tab.</summary>
    internal readonly record struct StepStates(bool Section, bool Rock, bool Pattern, bool Charging, bool Timing, int WarningCount);
    private enum StepMark { None, Todo, Done, Stale, Warnings }
    private bool _canCompute = true;
    private bool _hasDesign;
    private bool _isStale;

    // Text-derived metrics (UI-28). Fixed pixel heights sized for 96 DPI clipped text once the
    // fonts scaled with the display; every height below is now font height plus padding.
    private static readonly Font TabFont = new("Segoe UI", 8.25f, FontStyle.Bold);
    private static readonly Font TitleFont = new("Segoe UI", 8.25f, FontStyle.Bold);
    private static readonly Font CaptionFont = new("Segoe UI", 7.25f);
    private static readonly Font LargeFont = new("Segoe UI", 7.5f);
    private static readonly Font LargeBoldFont = new("Segoe UI", 7.5f, FontStyle.Bold);
    private static readonly Font SmallFont = new("Segoe UI", 8f);
    private static readonly int QuickRowHeight = Math.Max(24, TitleFont.Height + 10);
    private static readonly int TabRowHeight = TabFont.Height + 14;
    private static readonly int CaptionHeight = CaptionFont.Height + 6;
    // 28px icon + three caption lines + padding (see RibbonButton).
    private static readonly int LargeIconBase = 28;
    private static readonly int SmallIconBase = 16;
    private static readonly int LargeButtonHeight = ScaleForSystemDpi(LargeIconBase) + 3 * LargeFont.Height + 12;
    private static readonly int SmallButtonHeight = Math.Max(30, SmallFont.Height + 12);

    private static int SystemDpi
    {
        get
        {
            using Graphics g = Graphics.FromHwnd(IntPtr.Zero);
            return (int)Math.Round(g.DpiX);
        }
    }

    private static int ScaleForSystemDpi(int pixels) => (int)Math.Round(pixels * SystemDpi / 96.0);

    private readonly Dictionary<Button, (IconId Icon, int BasePixels)> _iconButtons = [];

    private int ScaledIcon(int basePixels) => (int)Math.Round(basePixels * DeviceDpi / 96.0);

    private static IconTone ToneFor(Button button) =>
        button.Tag as string == RibbonCommands.Compute && button.BackColor == UiPalette.Accent ? IconTone.OnAccent : IconTone.Normal;

    private void SetButtonIcon(Button button, IconId icon, int basePixels)
    {
        _iconButtons[button] = (icon, basePixels);
        RefreshButtonIcon(button);
    }

    private void RefreshButtonIcon(Button button)
    {
        if (!_iconButtons.TryGetValue(button, out (IconId Icon, int BasePixels) entry))
        {
            return;
        }

        Image? old = button.Image;
        button.Image = IconFactory.Get(entry.Icon, ScaledIcon(entry.BasePixels), ToneFor(button));
        old?.Dispose();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        foreach (Button button in _iconButtons.Keys)
        {
            RefreshButtonIcon(button);
        }
    }

    /// <summary>Height the ribbon needs so no text is clipped at the current display scaling.</summary>
    public static int PreferredRibbonHeight =>
        QuickRowHeight + TabRowHeight + 4 + LargeButtonHeight + CaptionHeight + 14;

    /// <summary>Height with only the quick-access row and the tabs (UI-31: Ctrl+F1).</summary>
    private static int CollapsedRibbonHeight => QuickRowHeight + TabRowHeight + 4;

    private bool _collapsed;
    private bool _peek; // collapsed, but opened by a click on a tab until a command runs

    /// <summary>Collapsed: only the tabs show. A click on a tab opens its commands until one is used.</summary>
    public bool Collapsed
    {
        get => _collapsed;
        set
        {
            _collapsed = value;
            _peek = false;
            ApplyCollapse();
        }
    }

    public int DesiredHeight => _collapsed && !_peek ? CollapsedRibbonHeight : PreferredRibbonHeight;
    public event EventHandler? DesiredHeightChanged;

    private void ApplyCollapse()
    {
        _groupStrip.Visible = !_collapsed || _peek;
        RenderTabs();
        DesiredHeightChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnTabClicked(string name)
    {
        bool same = _selectedTab.Equals(name, StringComparison.OrdinalIgnoreCase);
        SelectedTab = name;
        if (_tabs.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Phase is DesignPhase phase)
        {
            PhaseRequested?.Invoke(this, phase);
        }
        if (!_collapsed) return;
        _peek = !(same && _peek);
        ApplyCollapse();
    }

    private void InvokeRibbonCommand(string command)
    {
        if (_collapsed && _peek)
        {
            _peek = false;
            ApplyCollapse();
        }
        CommandInvoked?.Invoke(this, command);
    }

    public RibbonShellControl()
    {
        Dock = DockStyle.Fill;
        Height = PreferredRibbonHeight;
        BackColor = UiPalette.Panel;
        Font = new Font("Segoe UI", 8.25f);
        DoubleBuffered = true;

        _tabs = BuildTabs();
        BuildLayout();
        SelectedTab = "Section";
    }

    public event EventHandler<string>? CommandInvoked;
    /// <summary>UI-44: a step tab was clicked by the user; the host selects the phase and the canvas view.</summary>
    public event EventHandler<DesignPhase>? PhaseRequested;
    /// <summary>UI-43: the File button was clicked; the host builds and shows its menu under <see cref="FileButtonScreenBounds"/>.</summary>
    public event EventHandler? FileMenuRequested;
    private Button? _fileButton;

    public Rectangle? FileButtonScreenBounds =>
        _fileButton is { IsHandleCreated: true, Visible: true } ? _fileButton.RectangleToScreen(_fileButton.ClientRectangle) : null;
    public event EventHandler? CollapseToggleRequested;
    public IReadOnlyList<string> TabNames => _tabs.Select(t => t.Name).ToArray();

    public IReadOnlyList<Button> VisibleCommandButtons => _visibleCommandButtons;

    public string SelectedTab
    {
        get => _selectedTab;
        set
        {
            string next = _tabs.Any(t => t.Name.Equals(value, StringComparison.OrdinalIgnoreCase)) ? value : "Section";
            if (_selectedTab.Equals(next, StringComparison.OrdinalIgnoreCase) && _groupStrip.Controls.Count > 0) return;
            _selectedTab = next;
            RenderTabs();
            RenderGroups();
        }
    }

    public void SetCommandState(bool canCompute, bool hasDesign, bool isStale)
    {
        bool outputMarkChanged = _hasDesign != hasDesign || _isStale != isStale;
        _canCompute = canCompute;
        _hasDesign = hasDesign;
        _isStale = isStale;
        if (outputMarkChanged) RenderTabs();
        ApplyCommandState();
    }

    public void SelectPhaseSilently(DesignPhase phase)
    {
        SelectedTab = _tabs.FirstOrDefault(t => t.Phase == phase)?.Name ?? "Section";
    }

    /// <summary>Edit/Delete hole follow the canvas selection; Add hole / Holes on line follow the design (see SetCommandState).</summary>
    public void SetHoleSelectionState(bool hasSelection)
    {
        if (_hasHoleSelection == hasSelection) return;
        _hasHoleSelection = hasSelection;
        ApplyCommandState();
    }

    /// <summary>UI-45: sets the done / needs-input marks on the step tabs. Design/stale come from SetCommandState.</summary>
    public void SetStepStates(StepStates states)
    {
        if (_steps == states) return;
        _steps = states;
        RenderTabs();
    }

    /// <summary>Shows a toggle command (Section view) as pressed or released.</summary>
    public void SetCommandChecked(string command, bool isChecked)
    {
        if (isChecked ? !_checkedCommands.Add(command) : !_checkedCommands.Remove(command)) return;
        ApplyCommandState();
    }

    private StepMark MarkFor(string tab) => tab switch
    {
        "Section" => _steps.Section ? StepMark.Done : StepMark.Todo,
        "Rock" => _steps.Rock ? StepMark.Done : StepMark.Todo,
        "Pattern" => _steps.Pattern ? StepMark.Done : StepMark.Todo,
        "Charging" => _steps.Charging ? StepMark.Done : StepMark.Todo,
        "Timing" => _steps.Timing ? StepMark.Done : StepMark.Todo,
        "Output" => !_hasDesign ? StepMark.Todo : _steps.WarningCount > 0 ? StepMark.Warnings : _isStale ? StepMark.Stale : StepMark.Done,
        _ => StepMark.None
    };

    private string MarkTooltip(string tab) => MarkFor(tab) switch
    {
        StepMark.Done => "Done",
        StepMark.Todo => "Needs input",
        StepMark.Stale => "Stale: recompute (F5)",
        StepMark.Warnings => _isStale
            ? $"Stale: recompute (F5); {_steps.WarningCount} warning{(_steps.WarningCount == 1 ? "" : "s")}"
            : $"{_steps.WarningCount} warning{(_steps.WarningCount == 1 ? "" : "s")}",
        _ => ""
    };

    private void PaintBadge(Graphics g, string tab, Rectangle bounds)
    {
        StepMark mark = MarkFor(tab);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int cy = bounds.Height / 2;
        int cx = 11;
        switch (mark)
        {
            case StepMark.Done:
                using (Pen pen = new(UiPalette.Ok, 2f))
                {
                    g.DrawLines(pen, new Point[] { new(cx - 4, cy), new(cx - 1, cy + 3), new(cx + 4, cy - 3) });
                }
                break;
            case StepMark.Todo:
                using (Brush grey = new SolidBrush(Color.FromArgb(160, 168, 176)))
                    g.FillEllipse(grey, cx - 3, cy - 3, 6, 6);
                break;
            case StepMark.Stale:
                using (Brush amber = new SolidBrush(UiPalette.Warning))
                    g.FillEllipse(amber, cx - 3, cy - 3, 6, 6);
                break;
            case StepMark.Warnings:
                TextRenderer.DrawText(g, $"! {_steps.WarningCount}", CaptionFont, new Rectangle(2, 0, bounds.Width, bounds.Height), UiPalette.Warning,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                break;
        }
    }

    private int BadgeWidth(string tab) =>
        MarkFor(tab) == StepMark.Warnings ? TextRenderer.MeasureText($"! {_steps.WarningCount}", CaptionFont).Width + 4 : 16;

    private void ApplyCommandState()
    {
        foreach (Button button in AllCommandButtons(this))
        {
            string command = button.Tag as string ?? "";
            button.Enabled = command switch
            {
                RibbonCommands.Compute => _canCompute,
                RibbonCommands.AddHole or RibbonCommands.HolesOnLine or RibbonCommands.SectionView => _hasDesign,
                RibbonCommands.EditHole or RibbonCommands.DeleteHole => _hasDesign && _hasHoleSelection,
                RibbonCommands.ExportPdf or RibbonCommands.ExportDxf or RibbonCommands.CsvSet or
                RibbonCommands.Schedules or RibbonCommands.MethodTrace or RibbonCommands.Warnings or
                RibbonCommands.PredictedOutcomes or RibbonCommands.OutputPage or RibbonCommands.Approval or RibbonCommands.FieldResults or RibbonCommands.FiringSequence or RibbonCommands.BlastSimulation =>
                    _hasDesign || command == RibbonCommands.FieldResults,
                _ => true
            };

            if (command == RibbonCommands.SectionView)
            {
                bool on = _checkedCommands.Contains(command);
                button.BackColor = on ? Color.FromArgb(214, 227, 241) : Color.White;
                button.FlatAppearance.BorderColor = on ? UiPalette.Accent : UiPalette.Border;
                button.AccessibleName = on ? "Section view, on" : "Section view, off";
            }

            if (command == RibbonCommands.Compute)
            {
                button.Text = (_isStale && _hasDesign ? "Recompute" : "Compute") + (ReferenceEquals(button, ComputeButton) ? "  F5" : "");
                button.BackColor = _canCompute ? UiPalette.Accent : Color.FromArgb(225, 229, 234);
                button.ForeColor = _canCompute ? Color.White : UiPalette.MutedText;
                RefreshButtonIcon(button);
            }
        }
    }

    private void BuildLayout()
    {
        TableLayoutPanel layout = new()
        {
            Dock = DockStyle.Fill,
            RowCount = 3,
            ColumnCount = 1,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
            BackColor = UiPalette.Panel
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, QuickRowHeight));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, TabRowHeight));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);

        _quickAccess.Dock = DockStyle.Fill;
        _quickAccess.WrapContents = false;
        _quickAccess.Margin = Padding.Empty;
        _quickAccess.BackColor = Color.White;
        _quickAccess.Padding = new Padding(6, 1, 0, 0);
        _quickAccess.Controls.Add(QuickButton(RibbonCommands.Save, IconId.Save, "Save (Ctrl+S)"));
        _quickAccess.Controls.Add(QuickButton(RibbonCommands.Print, IconId.Print, "Print the Round Sheet (Ctrl+P)"));
        _quickAccess.Controls.Add(QuickButton(RibbonCommands.Undo, IconId.Undo, "Undo (Ctrl+Z)"));
        _quickAccess.Controls.Add(QuickButton(RibbonCommands.Redo, IconId.Redo, "Redo (Ctrl+Y)"));
        _quickAccess.Controls.Add(new Label
        {
            Text = Branding.ProductName,
            AutoSize = false,
            Width = TextRenderer.MeasureText(Branding.ProductName, TitleFont).Width + 24,
            Height = QuickRowHeight - 4,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = UiPalette.MutedText,
            Font = TitleFont,
            Margin = new Padding(10, 0, 0, 0)
        });
        layout.Controls.Add(_quickAccess, 0, 0);

        _tabStrip.Dock = DockStyle.Fill;
        _tabStrip.WrapContents = false;
        _tabStrip.Padding = new Padding(4, 0, 0, 0);
        _tabStrip.BackColor = UiPalette.PanelHeader;
        layout.Controls.Add(_tabStrip, 0, 1);

        _groupStrip.Dock = DockStyle.Fill;
        _groupStrip.WrapContents = false;
        _groupStrip.AutoScroll = true;
        _groupStrip.Padding = new Padding(6, 4, 6, 0);
        _groupStrip.BackColor = UiPalette.Panel;
        // Mockup: the round's method, class and compute state sit beside one Compute (F5) button at the right end of
        // the ribbon, the same on every tab (UI-31 kept Compute reachable from every tab in the quick-access row).
        Panel commandRow = new() { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = UiPalette.Panel };
        commandRow.Controls.Add(_groupStrip);
        commandRow.Controls.Add(_computePanel = BuildComputePanel());
        commandRow.SizeChanged += (_, _) => FitComputePanel();
        layout.Controls.Add(commandRow, 0, 2);

        RenderTabs();
    }

    private readonly Label _summary = new()
    {
        AutoSize = false,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleRight,
        Font = new Font("Segoe UI", 8.25f),
        ForeColor = UiPalette.Text,
        Padding = new Padding(0, 0, 8, 0),
        AutoEllipsis = true
    };

    /// <summary>The Compute button at the right end of the ribbon (the same control on every tab).</summary>
    public Button ComputeButton { get; private set; } = null!;

    private TableLayoutPanel BuildComputePanel()
    {
        int width = ScaleForSystemDpi(330);
        TableLayoutPanel panel = new()
        {
            Dock = DockStyle.Right,
            Width = width,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = new Padding(0, 6, 8, 6),
            BackColor = UiPalette.Panel
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ScaleForSystemDpi(96)));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.Controls.Add(_summary, 0, 0);
        Button compute = new()
        {
            Text = "Compute",
            Tag = RibbonCommands.Compute,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            FlatStyle = FlatStyle.Flat,
            Font = LargeBoldFont,
            BackColor = UiPalette.Accent,
            ForeColor = Color.White,
            TextImageRelation = TextImageRelation.ImageAboveText,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            AccessibleName = "Compute (F5)"
        };
        compute.FlatAppearance.BorderSize = 0;
        SetButtonIcon(compute, IconId.Compute, LargeIconBase);
        compute.Click += (_, _) => CommandInvoked?.Invoke(this, RibbonCommands.Compute);
        _toolTips.SetToolTip(compute, "Compute the blast design (F5)");
        panel.Controls.Add(compute, 1, 0);
        ComputeButton = compute;
        return panel;
    }

    /// <summary>Method, rock class and compute state shown beside the Compute button, e.g. "NTNU parallel cut · Class III" / "Computed 07:59".</summary>
    public void SetDesignSummary(string method, string state)
    {
        string text = $"Method {method}\n{state}";
        if (_summary.Text == text) return;
        _summary.Text = text;
        _summary.ForeColor = state.StartsWith("Computed", StringComparison.Ordinal) ? UiPalette.Text : UiPalette.MutedText;
        _toolTips.SetToolTip(_summary, $"{method}. {state}.");
    }

    private void RenderTabs()
    {
        _tabStrip.SuspendLayout();
        _tabStrip.Controls.Clear();
        _tabButtons.Clear();

        // UI-43: File opens the application menu; it is a menu button, not a tab, so it is not in _tabs.
        Button file = new()
        {
            Text = "File",
            Height = TabRowHeight - 2,
            Width = 58,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(0, 2, 6, 0),
            Cursor = Cursors.Hand,
            Font = TabFont,
            BackColor = UiPalette.Accent,
            ForeColor = Color.White,
            UseVisualStyleBackColor = false,
            AccessibleName = "File menu"
        };
        file.FlatAppearance.BorderSize = 1;
        file.FlatAppearance.BorderColor = UiPalette.Accent;
        file.FlatAppearance.MouseOverBackColor = Color.FromArgb(62, 112, 163);
        file.Click += (_, _) => FileMenuRequested?.Invoke(this, EventArgs.Empty);
        _toolTips.SetToolTip(file, "File: new, open, save, import and export");
        _fileButton = file;
        _tabStrip.Controls.Add(file);

        foreach (RibbonTabSpec tab in _tabs)
        {
            bool step = tab.Phase is not null;
            int badge = step ? BadgeWidth(tab.Name) : 0;
            Button button = new()
            {
                Text = tab.Name,
                Tag = tab.Name,
                Height = TabRowHeight - 2,
                Width = Math.Max(64, TextRenderer.MeasureText(tab.Name, TabFont).Width + 28 + badge),
                Padding = new Padding(badge, 0, 0, 0),
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 2, 2, 0),
                Cursor = Cursors.Hand,
                Font = TabFont
            };
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = UiPalette.Border;
            button.Click += (_, _) => OnTabClicked((string)button.Tag);
            if (step)
            {
                string tabName = tab.Name;
                button.Paint += (_, e) => PaintBadge(e.Graphics, tabName, button.ClientRectangle);
                _toolTips.SetToolTip(button, MarkTooltip(tabName));
            }
            _tabButtons.Add(tab.Name, button);
            _tabStrip.Controls.Add(button);
        }

        Button help = new()
        {
            Text = "?",
            Height = TabRowHeight - 2,
            Width = 30,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(10, 2, 0, 0),
            BackColor = UiPalette.PanelHeader,
            ForeColor = UiPalette.Text,
            Font = TabFont,
            Cursor = Cursors.Hand,
            AccessibleName = "Getting started"
        };
        help.FlatAppearance.BorderColor = UiPalette.Border;
        help.Click += (_, _) => CommandInvoked?.Invoke(this, RibbonCommands.Documentation);
        _toolTips.SetToolTip(help, "Getting started and keyboard shortcuts");
        _tabStrip.Controls.Add(help);

        Button collapse = new()
        {
            Text = _collapsed ? "▼" : "▲",
            Height = TabRowHeight - 2,
            Width = 38,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(4, 2, 0, 0),
            BackColor = UiPalette.PanelHeader,
            ForeColor = UiPalette.MutedText,
            Font = CaptionFont,
            Cursor = Cursors.Hand,
            AccessibleName = _collapsed ? "Show the ribbon" : "Hide the ribbon"
        };
        collapse.FlatAppearance.BorderColor = UiPalette.Border;
        collapse.Click += (_, _) => CollapseToggleRequested?.Invoke(this, EventArgs.Empty);
        _toolTips.SetToolTip(collapse, (_collapsed ? "Show the ribbon" : "Hide the ribbon") + " (Ctrl+F1)");
        _tabStrip.Controls.Add(collapse);

        foreach ((string name, Button button) in _tabButtons)
        {
            bool selected = name.Equals(_selectedTab, StringComparison.OrdinalIgnoreCase);
            button.BackColor = selected ? Color.White : UiPalette.PanelHeader;
            button.ForeColor = UiPalette.Text;
        }

        _tabStrip.ResumeLayout();
    }

    private void RenderGroups()
    {
        _groupStrip.SuspendLayout();
        _groupStrip.Controls.Clear();
        foreach (Button gone in _iconButtons.Keys.Where(b => b.Parent is null).ToList())
        {
            _iconButtons.Remove(gone);
        }

        _visibleCommandButtons.Clear();

        RibbonTabSpec tab = _tabs.First(t => t.Name.Equals(_selectedTab, StringComparison.OrdinalIgnoreCase));
        foreach (RibbonGroupSpec group in tab.Groups)
        {
            _groupStrip.Controls.Add(CreateGroup(group));
        }

        ApplyCommandState();
        _groupStrip.ResumeLayout();
        FitComputePanel();
    }

    private TableLayoutPanel? _computePanel;

    /// <summary>UI-20: when a tab's commands do not fit beside the Compute area (Output at 1366 x 768 showed two scroll
    /// bars), the method / state text gives way first and only the Compute button stays; it is also in its tooltip.</summary>
    private void FitComputePanel()
    {
        if (_computePanel?.Parent is not { } row || row.Width <= 0) return;
        int full = ScaleForSystemDpi(330), compact = ScaleForSystemDpi(96) + _computePanel.Padding.Horizontal;
        int content = _groupStrip.Padding.Horizontal + _groupStrip.Controls.Cast<Control>().Sum(c => c.Width + c.Margin.Horizontal);
        bool fits = content <= row.Width - full;
        int width = fits ? full : compact;
        if (_computePanel.Width == width) return;
        _computePanel.Width = width;
        _summary.Visible = fits;
        _computePanel.ColumnStyles[0].Width = fits ? 100 : 0;
    }

    private Control CreateGroup(RibbonGroupSpec group)
    {
        TableLayoutPanel panel = new()
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            RowCount = 2,
            ColumnCount = 1,
            Margin = new Padding(0, 0, 6, 0),
            Padding = new Padding(4, 0, 4, 0),
            BackColor = UiPalette.Panel
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, CaptionHeight));

        FlowLayoutPanel buttons = new()
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            BackColor = UiPalette.Panel,
            Margin = Padding.Empty,
            // A group of small buttons only is as tall as the others, so all captions share one line.
            MinimumSize = new Size(0, LargeButtonHeight)
        };
        // UI-29: small buttons stack in columns under each other (as in an Office ribbon)
        // instead of running side by side, which pushed the Results tab past 1366 px.
        int perColumn = Math.Max(1, LargeButtonHeight / (SmallButtonHeight + 2));
        FlowLayoutPanel? column = null;
        foreach (RibbonButtonSpec spec in group.Buttons)
        {
            Button button = RibbonButton(spec);
            _visibleCommandButtons.Add(button);
            if (spec.Large)
            {
                column = null;
                buttons.Controls.Add(button);
                continue;
            }
            if (column is null || column.Controls.Count >= perColumn)
            {
                column = new FlowLayoutPanel
                {
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    FlowDirection = FlowDirection.TopDown,
                    WrapContents = false,
                    BackColor = UiPalette.Panel,
                    Margin = Padding.Empty
                };
                buttons.Controls.Add(column);
            }
            button.Margin = new Padding(2, 0, 2, 2);
            column.Controls.Add(button);
        }
        foreach (FlowLayoutPanel col in buttons.Controls.OfType<FlowLayoutPanel>())
        {
            int widest = col.Controls.Cast<Control>().Max(c => c.Width);
            foreach (Control c in col.Controls) c.Width = widest;
        }
        panel.Controls.Add(buttons, 0, 0);

        Label caption = new()
        {
            Text = group.Caption,
            Height = CaptionHeight,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = UiPalette.MutedText,
            Font = CaptionFont
        };
        panel.Controls.Add(caption, 0, 1);

        panel.Paint += (_, e) =>
        {
            using Pen pen = new(UiPalette.Border);
            e.Graphics.DrawLine(pen, panel.Width - 1, 3, panel.Width - 1, panel.Height - 5);
        };

        return panel;
    }

    private Button RibbonButton(RibbonButtonSpec spec)
    {
        Button button = new()
        {
            Text = spec.Text,
            Tag = spec.Command,
            // Small-button width bumped 116->132 (2026-08-23): "Method Trace" and "Field
            // Results" were getting AutoEllipsis-truncated to "Metho..."/"Field ..." at 116px -
            // found via --screenshot-ui-audit, not guessed. Shorter captions (Warnings,
            // Vibration, Learning) already fit fine and are unaffected by the extra width.
            // UI-29: widths derive from the caption text. Fixed 86/132 px did not scale with the
            // display, so at 150% "Inclination", "Generator" and even "Compute" broke mid-word.
            Width = spec.Large
                ? LargeButtonWidth(spec.Command == RibbonCommands.Compute ? "Recompute" : spec.Text)
                : SmallButtonWidth(spec.Text),
            // Large-button height bumped 68->92 (2026-08-23): any 3-line-wrapped caption (e.g.
            // "Define Tunnel Section", "Heading & Benching") had the 28px icon visually
            // overlapping the middle text line - 68px never had room for icon + 3 text lines.
            // Verified empirically via --screenshot-ui-audit across several intermediate
            // values (76/84 still overlapped slightly); re-check with a screenshot if a future
            // caption change makes this tight again.
            Height = spec.Large ? LargeButtonHeight : SmallButtonHeight,
            Margin = new Padding(2, 0, 2, 0),
            Padding = spec.Large ? new Padding(3, 3, 3, 2) : new Padding(5, 2, 5, 2),
            FlatStyle = FlatStyle.Flat,
            BackColor = spec.Command == RibbonCommands.Compute ? UiPalette.Accent : Color.White,
            ForeColor = spec.Command == RibbonCommands.Compute ? Color.White : UiPalette.Text,
            TextImageRelation = spec.Large ? TextImageRelation.ImageAboveText : TextImageRelation.ImageBeforeText,
            ImageAlign = spec.Large ? ContentAlignment.TopCenter : ContentAlignment.MiddleLeft,
            TextAlign = spec.Large ? ContentAlignment.BottomCenter : ContentAlignment.MiddleLeft,
            Cursor = Cursors.Hand,
            Font = spec.Large ? (spec.Command == RibbonCommands.Compute ? LargeBoldFont : LargeFont) : SmallFont,
            AutoEllipsis = true,
            UseMnemonic = false, // ribbon buttons are mouse-driven; without this, "&" in a
            // caption (e.g. "Heading & Benching") is consumed as a mnemonic-escape marker
            // during WinForms' internal wrap measurement but not during paint, so the
            // measured and rendered text disagree and the icon overlaps the text. Escaping
            // with "&&" for a literal "&" is then unnecessary too.
            UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderColor = spec.Command == RibbonCommands.Compute ? UiPalette.Accent : UiPalette.Border;
        SetButtonIcon(button, spec.Icon, spec.Large ? LargeIconBase : SmallIconBase);
        button.Click += (_, _) => InvokeRibbonCommand(spec.Command);
        _toolTips.SetToolTip(button, spec.Command switch
        {
            RibbonCommands.ReportGenerator => "Full report set: HTML, PDF, DXF and every CSV",
            RibbonCommands.ExportPdf => "Round Sheet as a PDF",
            RibbonCommands.ExportDxf => "Drawing as a DXF file only",
            RibbonCommands.CsvSet => "The CSV tables only",
            RibbonCommands.DemoDefaults => "Start a new round with complete demo values",
            RibbonCommands.Recover => "Recover unsaved work of a session that ended without a save",
            RibbonCommands.ImportExplosives or RibbonCommands.ExportExplosives => spec.Text + " of the explosive library",
            RibbonCommands.ImportDetonatorSeries => spec.Text + " into the user library (appears in the MS and LP series lists)",
            RibbonCommands.SectionView => "Section view (F7): drag the H-H / V-V lines to move the section planes and see the drill holes on that plane. Off by default.",
            RibbonCommands.QuickStart => "Open the quick start guide (a local file, no network)",
            RibbonCommands.ImportRockUnits or RibbonCommands.ExportRockUnits => spec.Text + " of the rock database",
            _ => spec.Text
        });
        return button;
    }

    /// <summary>Wide enough for the longest single word (so no word is ever split) and for
    /// the caption to fit in at most three lines.</summary>
    internal static int LargeButtonWidth(string text)
    {
        TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        int longestWord = text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Max(w => TextRenderer.MeasureText(w, LargeBoldFont, Size.Empty, flags).Width);
        int minimum = LargeFont.Height * 4;
        // Flat buttons wrap inside border + Padding + an internal text margin: ~32 px measured.
        return Math.Max(minimum, longestWord + 32);
    }

    internal static int SmallButtonWidth(string text)
    {
        int textWidth = TextRenderer.MeasureText(text, SmallFont).Width;
        return ScaleForSystemDpi(SmallIconBase) + 10 + 6 + textWidth + 8;
    }

    private Button QuickButton(string command, IconId icon, string tooltip)
    {
        Button button = new()
        {
            Tag = command,
            Width = Math.Max(24, ScaleForSystemDpi(SmallIconBase) + 8),
            Height = QuickRowHeight - 4,
            Margin = new Padding(1, 0, 1, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderColor = Color.White;
        button.FlatAppearance.MouseOverBackColor = UiPalette.PanelHeader;
        SetButtonIcon(button, icon, SmallIconBase);
        button.Click += (_, _) => CommandInvoked?.Invoke(this, command);
        button.AccessibleName = tooltip;
        _toolTips.SetToolTip(button, tooltip);
        return button;
    }

    private static IEnumerable<Button> AllCommandButtons(Control root)
    {
        foreach (Control child in root.Controls)
        {
            if (child is Button button && button.Tag is string tag && !string.IsNullOrWhiteSpace(tag))
            {
                yield return button;
            }

            foreach (Button nested in AllCommandButtons(child))
            {
                yield return nested;
            }
        }
    }

    private static List<RibbonTabSpec> BuildTabs() =>
    [
        // UI-44: one tab per design step, in working order. File commands live in the File menu (UI-43).
        new("Section", DesignPhase.Profile,
        [
            new("Section", [Large("Define section", IconId.StandardProfile, RibbonCommands.StandardProfile), Large("Heading and bench", IconId.ZoneTable, RibbonCommands.StagedExcavation), Large("Clear canvas", IconId.DeleteHole, RibbonCommands.ClearCanvas)]),
            new("Orientation", [Large("Inclination", IconId.Advance, RibbonCommands.TunnelInclination)]),
            new("Measure", [Large("Measure", IconId.AreaCalculation, RibbonCommands.Measure), Large("Add dimension", IconId.EditDimensions, RibbonCommands.AddDimension)])
        ]),
        new("Rock", DesignPhase.Rock,
        [
            new("Rock mass", [Large("Rock properties", IconId.RockProperties, RibbonCommands.RockProperties), Large("Rock mass quality", IconId.RockClass, RibbonCommands.RockMassQuality), Large("Q logging", IconId.QLogging, RibbonCommands.QLogging)])
        ]),
        new("Pattern", DesignPhase.Pattern,
        [
            new("Drilling", [Large("Drilling and cut", IconId.Equipment, RibbonCommands.DrillingDetails)]),
            new("Holes", [Large("Add hole", IconId.AddHole, RibbonCommands.AddHole), Large("Holes on line", IconId.HolesOnLine, RibbonCommands.HolesOnLine), Large("Edit hole", IconId.EditHole, RibbonCommands.EditHole), Large("Delete hole", IconId.DeleteHole, RibbonCommands.DeleteHole)]),
            new("Inspect", [Large("Section view", IconId.SectionView, RibbonCommands.SectionView)])
        ]),
        new("Charging", DesignPhase.Charging,
        [
            new("Explosive", [Large("Explosive", IconId.ExplosiveLibrary, RibbonCommands.ExplosiveDetails)]),
            new("Charging", [Large("Charging adjustments", IconId.ZoneChargingTable, RibbonCommands.ZoneChargingTable), Large("Charging table", IconId.ZoneTable, RibbonCommands.ChargingTable)])
        ]),
        new("Timing", DesignPhase.Timing,
        [
            new("Initiation", [Large("Delays and vibration", IconId.DetonatorSystem, RibbonCommands.FiringDetails)]),
            new("Tables", [Large("Delay table", IconId.DelayLabels, RibbonCommands.DelayTable), Large("Firing sequence", IconId.FiringSimulation, RibbonCommands.FiringSequence), Large("Blast simulation", IconId.FiringSimulation, RibbonCommands.BlastSimulation)])
        ]),
        new("Output", DesignPhase.RoundSheet,
        [
            new("Sheets", [Large("Round sheet", IconId.RoundSheet, RibbonCommands.OutputPage), Large("Model view", IconId.StandardProfile, RibbonCommands.DesignView)]),
            new("Export", [Large("PDF", IconId.ExportPdf, RibbonCommands.ExportPdf), Large("DXF", IconId.ExportDxf, RibbonCommands.ExportDxf), Large("CSV set", IconId.CsvSet, RibbonCommands.CsvSet), Large("Report set", IconId.Passport, RibbonCommands.ReportGenerator)]),
            new("Review", [Large("Method trace", IconId.MethodTrace, RibbonCommands.MethodTrace), Large("Warnings", IconId.Warnings, RibbonCommands.Warnings), Large("Field results", IconId.FieldResults, RibbonCommands.FieldResults), Large("Approval", IconId.ProjectInformation, RibbonCommands.Approval)]),
            new("Support", [Large("Quick start", IconId.About, RibbonCommands.QuickStart), Large("Report a problem", IconId.ReportProblem, RibbonCommands.ReportProblem)])
        ])
    ];

    private static RibbonButtonSpec Large(string text, IconId icon, string command) => new(text, icon, command, true);
    private static RibbonButtonSpec Small(string text, IconId icon, string command) => new(text, icon, command, false);

    private sealed record RibbonTabSpec(string Name, DesignPhase? Phase, IReadOnlyList<RibbonGroupSpec> Groups);
    private sealed record RibbonGroupSpec(string Caption, IReadOnlyList<RibbonButtonSpec> Buttons);
    private sealed record RibbonButtonSpec(string Text, IconId Icon, string Command, bool Large);
}
