using System.Drawing.Drawing2D;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Engine.Display;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.UI;

public enum CanvasViewMode
{
    Pattern,
    Delay,
    Charging
}

public enum CanvasDraftTool
{
    None,
    Line,
    Curve,
    Circle,
    HoleLine   // two-click line pick for Hole-on-Line placement; fires HoleLineCompleted then exits
}

internal enum SectionLineDrag
{
    None,
    Horizontal,
    Vertical
}

[Flags]
public enum CanvasDisplayOptions
{
    None = 0,
    Grid = 1,
    HoleLabels = 2,
    HoleBottoms = 4,
    Rulers = 8,
    Legend = 16,            // Reserved legacy flag; the hole legend now lives in the right panel.
    DetonatorLabels = 32,   // per-hole detonator interval text in Pattern view
    ZoneLines = 64,         // zone connection / ring polylines
    ChargeColour = 128,     // overlay charge-density colour on holes in Pattern view
    LookoutLines = 256,     // draw hole-bottom / toe position markers (lookout angle visualisation)
    DelayMonochrome = 512,  // Detonator Layout sheet: plain black/white holes with delay numbers, instead of per-interval colour
    CartridgeCount = 1024,  // Detonator Layout sheet: show "n pcs" cartridge count per hole (off by default above 25 m2 face)
    DamageCut = 2048,       // Holmberg-Persson predicted damage circles around cut holes
    DamageProduction = 4096,// Predicted damage circles around stoping/auxiliary/lifter holes
    DamageContour = 8192,   // Predicted damage circles around contour holes
    DamageEnvelope = 16384, // Translucent union-style envelope for all enabled damage groups
    TimingContours = 32768, // UI-25: Delay view, thin polylines joining holes of equal delay number (off by default)
    ScreenLegend = 65536,   // UI-25: compact symbol legend overlay on the interactive Design View (on by default)
    // Default: clean professional drawing — grid off, IDs + delay numbers on; the on-screen symbol legend overlay is on
    Default = HoleLabels | Rulers | DetonatorLabels | ZoneLines | ScreenLegend
}

public sealed class CanvasCoordinateEventArgs(double localX, double localY, double? measuredLength) : EventArgs
{
    public double LocalX { get; } = localX;
    public double LocalY { get; } = localY;
    public double? MeasuredLength { get; } = measuredLength;
}

public sealed partial class BlastCanvasControl : Control
{
    // UI-29: ruler bands derive from the 7 pt label font. Fixed 22/30 px clipped the labels and
    // ran the first one into the "m" corner box ("m-16") at 150% display scaling.
    private static readonly int RulerLabelHeight = new Font("Segoe UI", 7).Height;
    private static readonly int RulerTop = Math.Max(22, RulerLabelHeight + 10);
    private static readonly int RulerLeft = Math.Max(30, TextRenderer.MeasureText("-20.5", new Font("Segoe UI", 7)).Width + 12);
    private const int HorizSvH = 112; // fixed bottom longitudinal section pane
    private const int CrossSvW = 150; // fixed right vertical section pane
    private const int SectionPaneGap = 6;
    private const int TitleBlockH = 80;   // sheet furniture: bottom-right title block, every sheet
    private const int LegendTableH = 132; // sheet furniture: legend/delay table above the V-V section pane
    private static readonly Font Font7 = new("Segoe UI", 7);
    private static readonly Font Font7Bold = new("Segoe UI", 7, FontStyle.Bold);
    private static readonly Font Font8 = new("Segoe UI", 8);
    private BlastDesign? _design;
    private DesignInput? _sectionInput;
    private float _scale = 1;
    private PointF _pan = new(0, 0);
    // UI-24: set by wheel zoom and pan; a resize re-fits only while it is false. ZoomToFit clears it.
    private bool _userAdjustedView;
    private string? _selectedHoleId;
    private double? _highlightDelayTimeMs;
    private string? _hoverHoleId;
    private readonly ToolTip _holeToolTip = new() { InitialDelay = 250, ReshowDelay = 100, AutoPopDelay = 8000 };
    private CanvasViewMode _viewMode = CanvasViewMode.Pattern;
    private bool _measureMode;
    private PointF? _measureStartWorld;
    private PointF? _measureEndWorld;
    private PointF? _holeLineCursorWorld;
    private bool _isPanning;
    private Point _lastPanPoint;
    private BlastHole? _dragHole;
    private Point _dragStartScreen;
    private bool _isDraggingHole;
    private SectionLineDrag _sectionLineDrag = SectionLineDrag.None;
    private double _horizontalSectionY;
    private double _verticalSectionX;
    private bool _suppressNextClick;
    private CanvasDraftTool _draftTool = CanvasDraftTool.None;
    private CanvasDisplayOptions _displayOptions = CanvasDisplayOptions.Default;
    private readonly List<DraftEntity> _draftEntities = [];
    private readonly List<PointF> _draftPoints = [];

    public event EventHandler<BlastHole>? HoleSelected;
    public event EventHandler<BlastHole>? HoleEditRequested;
    public event EventHandler<(PointF P1, PointF P2)>? HoleLineCompleted;
    public event EventHandler<BlastHole>? HoleDragStarted;
    public event EventHandler<BlastHole>? HoleDragCompleted;
    public event EventHandler<CanvasCoordinateEventArgs>? CoordinateChanged;
    public event EventHandler? ConstructionChanged;
    public string? SelectedHoleId => _selectedHoleId;
    public double? HighlightedDelayTimeMs => _highlightDelayTimeMs;

    /// <summary>
    /// True for the printable Output Page canvas. False for the clean interactive Design View.
    /// </summary>
    public bool SheetFurnitureEnabled { get; set; } = true;

    public BlastCanvasControl()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        ResizeRedraw = true;
        BackColor = Color.White;
        Dock = DockStyle.Fill;
    }

    public void LoadDesign(BlastDesign? design)
    {
        _design = design;
        if (design is not null) _sectionInput = design.Input;
        _selectedHoleId = null;
        ZoomToFit();
        Invalidate();
    }

    /// <summary>UI-21: swaps in a recalculated design object without touching zoom, pan or selection.</summary>
    public void ReplaceDesign(BlastDesign design)
    {
        _design = design;
        _sectionInput = design.Input;
        Invalidate();
    }

    public void LoadSection(DesignInput input, bool zoomToFit = false)
    {
        _sectionInput = input;
        if (zoomToFit || _scale <= 1.01f) ZoomToFit();
        Invalidate();
    }

    public void SetMeasureMode(bool enabled)
    {
        _measureMode = enabled;
        if (!enabled)
        {
            _measureStartWorld = null;
            _measureEndWorld = null;
        }
        Cursor = enabled ? Cursors.Cross : Cursors.Default;
        Invalidate();
    }

    public void SetDraftTool(CanvasDraftTool tool)
    {
        _draftTool = tool;
        _draftPoints.Clear();
        if (tool != CanvasDraftTool.None) _measureMode = false;
        Cursor = tool == CanvasDraftTool.None ? Cursors.Default : Cursors.Cross;
        Invalidate();
    }

    public void ClearDraftEntities()
    {
        _draftEntities.Clear();
        _draftPoints.Clear();
        Invalidate();
        ConstructionChanged?.Invoke(this, EventArgs.Empty);
    }

    public List<ConstructionEntity> GetConstructionEntities() =>
        _draftEntities.Select(entity => new ConstructionEntity
        {
            Type = entity.Tool switch
            {
                CanvasDraftTool.Line => ConstructionEntityType.Line,
                CanvasDraftTool.Curve => ConstructionEntityType.Curve,
                CanvasDraftTool.Circle => ConstructionEntityType.Circle,
                _ => ConstructionEntityType.Line
            },
            Points = entity.Points.Select(p => new ConstructionPoint(p.X, p.Y)).ToList()
        }).ToList();

    public void LoadConstructionEntities(IEnumerable<ConstructionEntity> entities)
    {
        _draftEntities.Clear();
        _draftPoints.Clear();
        foreach (ConstructionEntity entity in entities)
        {
            CanvasDraftTool tool = entity.Type switch
            {
                ConstructionEntityType.Line => CanvasDraftTool.Line,
                ConstructionEntityType.Curve => CanvasDraftTool.Curve,
                ConstructionEntityType.Circle => CanvasDraftTool.Circle,
                _ => CanvasDraftTool.Line
            };
            List<PointF> points = entity.Points.Select(p => new PointF((float)p.X, (float)p.Y)).ToList();
            if (points.Count >= RequiredPointCount(tool)) _draftEntities.Add(new DraftEntity(tool, points));
        }
        Invalidate();
    }

    public void SelectHole(string? holeId)
    {
        _selectedHoleId = holeId;
        Invalidate();
    }

    public void HighlightDelay(double? delayTimeMs)
    {
        _highlightDelayTimeMs = delayTimeMs;
        Invalidate();
    }

    public void SetViewMode(CanvasViewMode mode)
    {
        _viewMode = mode;
        Invalidate();
    }

    public bool HasDisplayOption(CanvasDisplayOptions option) => _displayOptions.HasFlag(option);
    public CanvasDisplayOptions DisplayOptions => _displayOptions;

    public void SetDisplayOption(CanvasDisplayOptions option, bool enabled)
    {
        SetDisplayOptions(enabled ? _displayOptions | option : _displayOptions & ~option);
    }

    /// <summary>UI-31: the toggles over the drawing follow changes made elsewhere (Options dialog, menus).</summary>
    public event EventHandler? DisplayOptionsChanged;


    public void SetDisplayOptions(CanvasDisplayOptions options)
    {
        if (_displayOptions == options) return;
        _displayOptions = options;
        Invalidate();
        DisplayOptionsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ZoomToFit()
    {
        DesignInput? input = CurrentInput();
        if (input is null || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        _userAdjustedView = false;
        TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
        double minX = profile.Parameters.GetValueOrDefault("MinX", -profile.Width / 2.0);
        double maxX = profile.Parameters.GetValueOrDefault("MaxX", profile.Width / 2.0);
        double minY = profile.Parameters.GetValueOrDefault("MinY", -profile.Height / 2.0);
        double maxY = profile.Parameters.GetValueOrDefault("MaxY", profile.Height / 2.0);
        double spanX = Math.Max(1, maxX - minX + 2);
        double spanY = Math.Max(1, maxY - minY + 2);
        Rectangle drawingArea = MainDrawingArea();
        double availableWidth = Math.Max(180, drawingArea.Width - 28);
        double availableHeight = Math.Max(120, drawingArea.Height - 24);
        _scale = (float)Math.Min(availableWidth / spanX, availableHeight / spanY);
        _scale = Math.Clamp(_scale, 8f, 220f);
        double centerX = (minX + maxX) / 2.0;
        double centerY = (minY + maxY) / 2.0;
        float screenCenterX = drawingArea.Left + (float)drawingArea.Width / 2f;
        float screenCenterY = drawingArea.Top + (float)drawingArea.Height / 2f;
        _pan = new PointF(screenCenterX - (float)(centerX * _scale), screenCenterY + (float)(centerY * _scale));
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!_userAdjustedView) ZoomToFit();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (!SheetFurnitureEnabled) e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        CanvasPalette pal = ActivePalette;
        List<RectangleF> obstacles = [];
        DesignInput? input = CurrentInput();
        if (input is null)
        {
            if (HasDisplayOption(CanvasDisplayOptions.Grid)) DrawScreenGrid(e.Graphics);
            TextRenderer.DrawText(e.Graphics, "Choose a tunnel section to display the drawing workspace", Font, ClientRectangle, Color.Gray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        GeometryResult g = GeometryCalculator.Compute(input);
        Func<double, double, PointF> map = (x, y) => WorldToScreen(x, y, g);
        if (HasDisplayOption(CanvasDisplayOptions.Grid)) DrawWorldGrid(e.Graphics, g);
        if (HasDisplayOption(CanvasDisplayOptions.Rulers)) DrawRulers(e.Graphics, g);

        Region previousClip = e.Graphics.Clip;
        e.Graphics.SetClip(MainDrawingArea());
        if (SheetFurnitureEnabled)
        {
            DrawOutline(e.Graphics, input, map);
            DrawSectionAxes(e.Graphics, input, g, map);
        }
        else
        {
            obstacles.AddRange(DrawModernAxes(e.Graphics, input, g, map, pal));
            DrawModernProfile(e.Graphics, input, map, pal);
        }
        if (!SheetFurnitureEnabled) DrawDraftEntities(e.Graphics, g, map);
        if (SectionPanesVisible)
        {
            if (SheetFurnitureEnabled) DrawMovableSectionLines(e.Graphics, input, g, map);
            else DrawModernSectionLines(e.Graphics, input, map, pal);
        }

        if (_design is null)
        {
            DrawMeasurement(e.Graphics, g, map);
            e.Graphics.Clip = previousClip;
            if (!SheetFurnitureEnabled) DrawScreenFurniture(e.Graphics, pal);
            return;
        }

        double maxCharge = Math.Max(0.01, _design.Pattern.Holes.Count == 0 ? 0 : _design.Pattern.Holes.Max(h => h.ChargeKg));
        if (_viewMode == CanvasViewMode.Delay)
        {
            if (SheetFurnitureEnabled) DrawDelaySequence(e.Graphics, _design, map, null);
            else obstacles.AddRange(DrawModernDelaySteps(e.Graphics, _design, map, pal, MainDrawingArea()));
        }
        if (HasDisplayOption(CanvasDisplayOptions.ZoneLines))
            DrawZoneConnectionLines(e.Graphics, _design, map);
        if (!SheetFurnitureEnabled && _viewMode == CanvasViewMode.Delay && HasDisplayOption(CanvasDisplayOptions.TimingContours))
            DrawTimingContours(e.Graphics, _design, map);
        if (!SheetFurnitureEnabled && HasDisplayOption(CanvasDisplayOptions.LookoutLines))
            DrawLookoutToeLine(e.Graphics, _design, map, pal);
        if (_viewMode == CanvasViewMode.Pattern && HasAnyDamageDisplayOption())
            DrawDamagePrediction(e.Graphics, _design, map);
        // UI_REDESIGN_SPEC_V2.md sec. 4/6 (BINDING, supersedes the old "keep the canvas clutter-
        // free" guidance): the canvas IS the output drawing sheet now, so it carries the same
        // furniture a printed sheet would - dimension chains and zone callouts on the Drilling
        // Pattern sheet, a title block and legend/delay table on every sheet.
        if (_viewMode == CanvasViewMode.Pattern && SheetFurnitureEnabled)
        {
            DrawDimensionChains(e.Graphics, input, g, map);
            DrawZoneCallouts(e.Graphics, _design, map);
            DrawCutDetailInset(e.Graphics, _design, MainDrawingArea());
        }
        // Label draws are deferred to a second pass (below) instead of being issued inline here,
        // so the interactive canvas can run greedy collision avoidance across ALL of a hole's
        // labels using the full, final set of marker positions. Sheet rendering
        // (SheetFurnitureEnabled=true - the exported/screenshotted round sheets) is NOT changed:
        // it still draws every label at its fixed offset with no collision check, so
        // sheet_*.png output stays pixel-identical to before this change.
        List<PendingHoleLabel> pendingLabels = [];
        // Interactive section view: the holes the H-H / V-V planes cut get a ring in the plane's colour.
        HashSet<string>? sliceH = null, sliceV = null;
        if (!SheetFurnitureEnabled && SectionPanesVisible)
        {
            sliceH = SectionSliceHoles(_design, horizontal: true).Select(x => x.HoleId).ToHashSet(StringComparer.Ordinal);
            sliceV = SectionSliceHoles(_design, horizontal: false).Select(x => x.HoleId).ToHashSet(StringComparer.Ordinal);
        }
        List<RectangleF> markerRects = [.. obstacles];
        foreach (BlastHole h in _design.Pattern.Holes)
        {
            PointF p = map(h.X, h.Y);
            if (HasDisplayOption(CanvasDisplayOptions.HoleBottoms) || HasDisplayOption(CanvasDisplayOptions.LookoutLines))
            {
                DrawHoleBottom(e.Graphics, map, h, p);
            }
            float r = h.Group == HoleGroupType.Empty ? 6 : 4;
            if (!SheetFurnitureEnabled) r = (float)CanvasDisplayMath.HoleRadiusPixels(h.Diameter, _scale, r);
            markerRects.Add(new RectangleF(p.X - r, p.Y - r, 2 * r, 2 * r));
            Color c = HoleColor(h, maxCharge);
            bool delayDimmed = _highlightDelayTimeMs.HasValue && Math.Abs(h.DelayTimeMs - _highlightDelayTimeMs.Value) > 0.01;
            if (delayDimmed) c = Color.FromArgb(75, c);
            if (!SheetFurnitureEnabled)
            {
                DrawHoleSymbol(e.Graphics, h.Group, p, r, pal.Adjust(c), pal);
                if (sliceH is not null && sliceV is not null)
                {
                    bool inH = sliceH.Contains(h.HoleId), inV = sliceV.Contains(h.HoleId);
                    if (inH || inV) DrawSectionSliceHalo(e.Graphics, p, r, inH, inV, pal);
                }
                bool hovered = string.Equals(_hoverHoleId, h.HoleId, StringComparison.Ordinal);
                if (hovered)
                {
                    using Pen hoverPen = new(pal.Accent, 2f);
                    e.Graphics.DrawEllipse(hoverPen, p.X - r - 4, p.Y - r - 4, 2 * (r + 4), 2 * (r + 4));
                }
            }
            else
            {
            using Pen pen = new(c, 2);
            using Brush brush = new SolidBrush(h.Group == HoleGroupType.Empty ? Color.White : c);
            if (h.Group == HoleGroupType.Lifter)
            {
                e.Graphics.FillRectangle(brush, p.X - r, p.Y - r, 2 * r, 2 * r);
                e.Graphics.DrawRectangle(pen, p.X - r, p.Y - r, 2 * r, 2 * r);
            }
            else
            {
                e.Graphics.FillEllipse(brush, p.X - r, p.Y - r, 2 * r, 2 * r);
                e.Graphics.DrawEllipse(pen, p.X - r, p.Y - r, 2 * r, 2 * r);
            }
            }
            if (string.Equals(_selectedHoleId, h.HoleId, StringComparison.OrdinalIgnoreCase))
            {
                using Pen selectedPen = new(SheetFurnitureEnabled ? Color.Black : pal.Text, 2) { DashStyle = DashStyle.Dash };
                e.Graphics.DrawEllipse(selectedPen, p.X - r - 7, p.Y - r - 7, 2 * (r + 7), 2 * (r + 7));
            }
            if (HasDisplayOption(CanvasDisplayOptions.HoleLabels))
            {
                // Delay view shows the DETONATOR interval number the way real blast drawings do
                // (plain number = MS short delay, Roman numeral = LP long period), not ms values.
                string label = _viewMode switch
                {
                    CanvasViewMode.Delay => h.IsEmpty
                        ? h.HoleId
                        : string.IsNullOrWhiteSpace(h.DetonatorLabel) ? $"{h.HoleId} [D{h.DelayNumber}]" : h.DetonatorLabel,
                    CanvasViewMode.Charging => string.IsNullOrWhiteSpace(h.ChargeCombinationId)
                        ? $"{h.HoleId} {h.ChargeKg:F1}"
                        : $"{h.HoleId} {h.ChargeCombinationId}",
                    _ => h.HoleId  // Pattern view: hole ID at top-right; detonator label drawn separately below
                };
                if (SheetFurnitureEnabled)
                {
                    TextRenderer.DrawText(e.Graphics, label, Font7, new Point((int)(p.X + r + 2), (int)(p.Y - r)), Color.Black);
                }
                else
                {
                    pendingLabels.Add(new PendingHoleLabel(h, p, r, label, Font7, pal.Text, LabelPriority(h)));
                }
            }
            // Detonator Layout sheet: optional per-hole cartridge-count readout ("n pcs"), off by
            // default above a 25 m2 face since it clutters larger patterns.
            if (_viewMode == CanvasViewMode.Delay && !h.IsEmpty && HasDisplayOption(CanvasDisplayOptions.CartridgeCount))
            {
                int pcs = (int)Math.Round(h.BottomCartridgeCount + h.ColumnCartridgeCount);
                Font pcsFont = new("Segoe UI", 6f, FontStyle.Italic);
                if (SheetFurnitureEnabled)
                {
                    using (pcsFont)
                    {
                        TextRenderer.DrawText(e.Graphics, $"{pcs} pcs", pcsFont,
                            new Point((int)(p.X + r + 2), (int)(p.Y + r + 1)), Color.FromArgb(90, 60, 20));
                    }
                }
                else
                {
                    pendingLabels.Add(new PendingHoleLabel(h, p, r, $"{pcs} pcs", pcsFont, Color.FromArgb(90, 60, 20), LabelPriority(h), BelowMarker: true, DisposeFont: true));
                }
            }
            // Detonator interval label — independent of hole-ID label toggle so engineers can
            // show delay numbers without hole IDs when reviewing firing sequence.
            if (_viewMode == CanvasViewMode.Pattern && !h.IsEmpty && !string.IsNullOrWhiteSpace(h.DetonatorLabel)
                && HasDisplayOption(CanvasDisplayOptions.DetonatorLabels))
            {
                Font detFont = new("Segoe UI", 6.5f, FontStyle.Bold);
                if (SheetFurnitureEnabled)
                {
                    using (detFont)
                    {
                        TextRenderer.DrawText(e.Graphics, h.DetonatorLabel, detFont,
                            new Point((int)(p.X + r + 2), (int)(p.Y + r + 1)), Color.FromArgb(0, 75, 155));
                    }
                }
                else
                {
                    pendingLabels.Add(new PendingHoleLabel(h, p, r, h.DetonatorLabel, detFont, pal.DetonatorText, LabelPriority(h), BelowMarker: true, DisposeFont: true));
                }
            }
        }
        if (!SheetFurnitureEnabled && pendingLabels.Count > 0)
        {
            DrawHoleLabelsWithCollisionAvoidance(e.Graphics, pendingLabels, markerRects);
        }

        DrawMeasurement(e.Graphics, g, map);
        e.Graphics.Clip = previousClip;
        if (!SheetFurnitureEnabled) DrawScreenFurniture(e.Graphics, pal);
        if (_viewMode == CanvasViewMode.Pattern && SheetFurnitureEnabled)
        {
            DrawSectionElevation(e.Graphics, _design);
            DrawVerticalSection(e.Graphics, _design);
        }
        else if (!SheetFurnitureEnabled && SectionPanesVisible)
        {
            DrawModernSectionPanes(e.Graphics, _design, pal);
        }
        // Title block and legend/delay table appear on every sheet (UI_REDESIGN_SPEC_V2.md sec. 6).
        if (SheetFurnitureEnabled)
        {
            DrawLegendTable(e.Graphics, _design);
            DrawTitleBlock(e.Graphics);
        }
    }

    /// <summary>
    /// One queued interactive-canvas label (hole-ID/delay/charging text, or a detonator/
    /// cartridge sub-label drawn just below the marker). Only used on the interactive canvas
    /// (SheetFurnitureEnabled=false) - see DrawHoleLabelsWithCollisionAvoidance.
    /// </summary>
    private sealed record PendingHoleLabel(
        BlastHole Hole, PointF Anchor, float Radius, string Text, Font Font, Color Color, int Priority,
        bool BelowMarker = false, bool DisposeFont = false);

    /// <summary>
    /// Lower number = placed first = more likely to keep its label when space runs out. The cut
    /// is the densest cluster on the sheet (many holes a few centimetres apart at typical zoom),
    /// so its labels are the most expendable; contour/lifter holes ring the perimeter with more
    /// room around them and are what an engineer scans first, so they win priority.
    /// </summary>
    private static int LabelPriority(BlastHole h) => h.Group switch
    {
        HoleGroupType.Contour => 0,
        HoleGroupType.Lifter => 1,
        HoleGroupType.Stoping => 2,
        HoleGroupType.Auxiliary => 3,
        HoleGroupType.Cut => 4,
        HoleGroupType.Empty => 4,
        _ => 5
    };

    /// <summary>
    /// Greedy label placement for the interactive canvas: draw labels in priority order: measure
    /// each label's rectangle, try a handful of candidate offsets around the hole marker, and
    /// skip the label entirely if every candidate collides with an already-placed label or any
    /// hole marker. Hole markers themselves are always drawn (by the caller, before this runs) -
    /// only the text can be dropped. Hidden labels remain available via the existing hover
    /// tooltip (OnMouseMove), which looks up hole info independently of what got drawn.
    /// </summary>
    private static void DrawHoleLabelsWithCollisionAvoidance(Graphics graphics, List<PendingHoleLabel> labels, List<RectangleF> markerRects)
    {
        List<RectangleF> placed = [];
        foreach (PendingHoleLabel item in labels.OrderBy(l => l.Priority).ThenBy(l => l.Anchor.Y).ThenBy(l => l.Anchor.X))
        {
            Size measured = TextRenderer.MeasureText(graphics, item.Text, item.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            float w = measured.Width;
            float hgt = measured.Height;
            float r = item.Radius;
            PointF a = item.Anchor;
            // Candidate offsets in preference order. A sub-label (detonator/cartridge count)
            // keeps its original "just below-right of the marker" spot as its first choice so it
            // doesn't jump around relative to a same-hole primary label that already claimed the
            // top-right slot; everything else tries right/left/above/below in that order.
            RectangleF[] candidates = item.BelowMarker
                ?
                [
                    new RectangleF(a.X + r + 2, a.Y + r + 1, w, hgt),
                    new RectangleF(a.X - r - 2 - w, a.Y + r + 1, w, hgt),
                    new RectangleF(a.X - w / 2, a.Y + r + 2 + hgt, w, hgt),
                    new RectangleF(a.X + r + 2, a.Y - r - 1 - hgt, w, hgt),
                    new RectangleF(a.X - r - 2 - w, a.Y - r - 1 - hgt, w, hgt),
                    new RectangleF(a.X + r + 2, a.Y + r + 1 + hgt, w, hgt),
                    new RectangleF(a.X - r - 2 - w, a.Y + r + 1 + hgt, w, hgt)
                ]
                :
                [
                    new RectangleF(a.X + r + 2, a.Y - r, w, hgt),
                    new RectangleF(a.X - r - 2 - w, a.Y - r, w, hgt),
                    new RectangleF(a.X - w / 2, a.Y - r - 2 - hgt, w, hgt),
                    new RectangleF(a.X - w / 2, a.Y + r + 2, w, hgt),
                    new RectangleF(a.X + r + 2, a.Y + r, w, hgt),
                    new RectangleF(a.X - r - 2 - w, a.Y + r, w, hgt),
                    new RectangleF(a.X + r + 2, a.Y - r - hgt, w, hgt),
                    new RectangleF(a.X - r - 2 - w, a.Y - r - hgt, w, hgt)
                ];

            RectangleF? chosen = null;
            foreach (RectangleF candidate in candidates)
            {
                bool collides = false;
                foreach (RectangleF m in markerRects)
                {
                    if (RectangleF.Inflate(candidate, 1.5f, 1f).IntersectsWith(m)) { collides = true; break; }
                }
                if (!collides)
                {
                    foreach (RectangleF pl in placed)
                    {
                        if (RectangleF.Inflate(candidate, 1.5f, 1f).IntersectsWith(pl)) { collides = true; break; }
                    }
                }
                if (!collides) { chosen = candidate; break; }
            }

            if (chosen is not null)
            {
                TextRenderer.DrawText(graphics, item.Text, item.Font, new Point((int)chosen.Value.X, (int)chosen.Value.Y), item.Color, TextFormatFlags.NoPadding);
                placed.Add(chosen.Value);
            }
            // else: every candidate collided - drop this label, keep the marker (drawn earlier).
            if (item.DisposeFont) item.Font.Dispose();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && ModifierKeys.HasFlag(Keys.Control)))
        {
            _isPanning = true;
            _lastPanPoint = e.Location;
            Cursor = Cursors.SizeAll;
        }
        else if (e.Button == MouseButtons.Left && !_measureMode
                 && _draftTool == CanvasDraftTool.None
                 && _viewMode == CanvasViewMode.Pattern && _design is not null
                 && TryHitSectionLine(e.Location, out SectionLineDrag sectionDrag))
        {
            _sectionLineDrag = sectionDrag;
            _lastSectionLine = sectionDrag;
            Focus(); // arrow keys nudge the line just grabbed
            Cursor = SectionCursor(sectionDrag);
        }
        else if (e.Button == MouseButtons.Left && !_measureMode
                 && _draftTool == CanvasDraftTool.None
                 && _viewMode == CanvasViewMode.Pattern && _design is not null)
        {
            BlastHole? hit = HitTest(e.Location);
            if (hit is not null)
            {
                _dragHole = hit;
                _dragStartScreen = e.Location;
            }
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_isDraggingHole && _dragHole is not null)
        {
            _isDraggingHole = false;
            Cursor = _measureMode ? Cursors.Cross : Cursors.Default;
            HoleDragCompleted?.Invoke(this, _dragHole);
            _dragHole = null;
            return;
        }
        _dragHole = null; // click without drag — let OnMouseClick handle selection
        if (_sectionLineDrag != SectionLineDrag.None)
        {
            _sectionLineDrag = SectionLineDrag.None;
            _suppressNextClick = true;
            Cursor = _measureMode ? Cursors.Cross : Cursors.Default;
        }
        if (_isPanning)
        {
            _isPanning = false;
            Cursor = _measureMode ? Cursors.Cross : Cursors.Default;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_sectionLineDrag != SectionLineDrag.None && e.Button == MouseButtons.Left && _design is not null)
        {
            GeometryResult gd = GeometryCalculator.Compute(_design.Input);
            PointF sectionWorld = ScreenToWorld(e.Location, gd);
            TunnelSectionProfile profile = TunnelSectionCatalog.Build(_design.Input);
            (double minX, double minY, double maxX, double maxY) = SectionBounds(profile);
            if (_sectionLineDrag == SectionLineDrag.Horizontal)
            {
                _horizontalSectionY = Math.Round(Math.Clamp(sectionWorld.Y, minY, maxY), 3);
            }
            else
            {
                _verticalSectionX = Math.Round(Math.Clamp(sectionWorld.X, minX, maxX), 3);
            }
            CoordinateChanged?.Invoke(this, new CanvasCoordinateEventArgs(sectionWorld.X, sectionWorld.Y, null));
            Invalidate();
            return;
        }

        // Hole drag: left button held over a detected hole, not panning
        if (_dragHole is not null && e.Button == MouseButtons.Left && !_isPanning)
        {
            float dx = e.X - _dragStartScreen.X;
            float dy = e.Y - _dragStartScreen.Y;
            if (!_isDraggingHole && Math.Sqrt(dx * dx + dy * dy) >= 4.0)
            {
                _isDraggingHole = true;
                HoleDragStarted?.Invoke(this, _dragHole);
                Cursor = Cursors.SizeAll;
            }
            if (_isDraggingHole)
            {
                GeometryResult gd = GeometryCalculator.Compute(_design!.Input);
                PointF wd = ScreenToWorld(e.Location, gd);
                _dragHole.X = Math.Round(wd.X, 3);
                _dragHole.Y = Math.Round(wd.Y, 3);
                CoordinateChanged?.Invoke(this, new CanvasCoordinateEventArgs(wd.X, wd.Y, null));
                Invalidate();
            }
            return;
        }

        if (_isPanning)
        {
            _pan = new PointF(_pan.X + e.X - _lastPanPoint.X, _pan.Y + e.Y - _lastPanPoint.Y);
            _userAdjustedView = true;
            _lastPanPoint = e.Location;
            Invalidate();
            return;
        }

        DesignInput? input = CurrentInput();
        if (input is null) return;
        GeometryResult g = GeometryCalculator.Compute(input);
        PointF world = ScreenToWorld(e.Location, g);
        if (_measureMode && _measureStartWorld is not null)
        {
            _measureEndWorld = world;
            Invalidate();
        }
        if (_draftTool == CanvasDraftTool.HoleLine && _draftPoints.Count == 1)
        {
            _holeLineCursorWorld = world;
            Invalidate();
        }
        CoordinateChanged?.Invoke(this, new CanvasCoordinateEventArgs(world.X, world.Y, CurrentMeasuredLength()));
        BlastHole? hover = _design is null ? null : HitTest(e.Location);
        string? hoverId = hover?.HoleId;
        if (!string.Equals(hoverId, _hoverHoleId, StringComparison.Ordinal))
        {
            _hoverHoleId = hoverId;
            string text = hover is null
                ? string.Empty
                : $"{hover.HoleId}  |  {hover.Group}  |  Delay {hover.DetonatorLabel} ({hover.DelayTimeMs:0} ms)\n" +
                  $"Charge {hover.ChargeKg:0.00} kg  |  Length {hover.Length:0.00} m  |  Angle {hover.Angle:0.0}°";
            _holeToolTip.SetToolTip(this, text);
            if (!SheetFurnitureEnabled) Invalidate();
        }
        if (!_measureMode && _draftTool == CanvasDraftTool.None && _viewMode == CanvasViewMode.Pattern && _design is not null)
        {
            bool overLine = TryHitSectionLine(e.Location, out SectionLineDrag sectionDrag);
            Cursor = overLine ? SectionCursor(sectionDrag) : Cursors.Default;
            SectionLineDrag hoverLine = overLine ? sectionDrag : SectionLineDrag.None;
            if (hoverLine != _hoverSectionLine)
            {
                _hoverSectionLine = hoverLine;
                if (!SheetFurnitureEnabled) Invalidate();
            }
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ZoomAbout(e.Location, e.Delta > 0 ? 1.12f : 1 / 1.12f);
    }

    /// <summary>Zooms about the centre of the drawing area (keyboard and ribbon).</summary>
    public void ZoomBy(float factor)
    {
        Rectangle area = MainDrawingArea();
        ZoomAbout(new Point(area.Left + area.Width / 2, area.Top + area.Height / 2), factor);
    }

    /// <summary>Pixels per metre of the drawing, for the smokes.</summary>
    internal float ViewScale => _scale;

    private void ZoomAbout(Point anchor, float factor)
    {
        if (CurrentInput() is null) return;
        float oldScale = _scale;
        _scale = Math.Clamp(_scale * factor, 8f, 220f);
        if (Math.Abs(_scale - oldScale) < 0.001f) return;
        _userAdjustedView = true;
        _pan = new PointF(anchor.X - (anchor.X - _pan.X) * (_scale / oldScale), anchor.Y - (anchor.Y - _pan.Y) * (_scale / oldScale));
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (_suppressNextClick)
        {
            _suppressNextClick = false;
            return;
        }
        if (_measureMode)
        {
            DesignInput? input = CurrentInput();
            if (input is null) return;
            GeometryResult g = GeometryCalculator.Compute(input);
            PointF world = ScreenToWorld(e.Location, g);
            if (_measureStartWorld is null || (_measureStartWorld is not null && _measureEndWorld is not null))
            {
                _measureStartWorld = world;
                _measureEndWorld = null;
            }
            else
            {
                _measureEndWorld = world;
            }
            Invalidate();
            return;
        }

        if (_draftTool != CanvasDraftTool.None)
        {
            DesignInput? input = CurrentInput();
            if (input is null) return;
            GeometryResult g = GeometryCalculator.Compute(input);
            AddDraftPoint(ScreenToWorld(e.Location, g));
            return;
        }

        BlastHole? hit = HitTest(e.Location);
        if (hit is null) return;
        _selectedHoleId = hit.HoleId;
        Invalidate();
        HoleSelected?.Invoke(this, hit);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left || _measureMode || _draftTool != CanvasDraftTool.None) return;
        if (TryHitSectionLine(e.Location, out SectionLineDrag sectionDrag))
        {
            if (sectionDrag == SectionLineDrag.Horizontal) _horizontalSectionY = 0;
            else _verticalSectionX = 0;
            _lastSectionLine = sectionDrag;
            _suppressNextClick = true;
            Invalidate();
            return;
        }
        BlastHole? hit = HitTest(e.Location);
        if (hit is null) return;
        HoleEditRequested?.Invoke(this, hit);
    }

    public BlastHole? TryHitHole(Point screenLocation) => HitTest(screenLocation);

    private BlastHole? HitTest(Point location)
    {
        if (_design is null) return null;
        if (!MainDrawingArea().Contains(location)) return null;
        GeometryResult g = GeometryCalculator.Compute(_design.Input);
        BlastHole? nearest = null;
        double best = double.MaxValue;
        foreach (BlastHole hole in _design.Pattern.Holes)
        {
            PointF p = WorldToScreen(hole.X, hole.Y, g);
            double dist = Math.Sqrt(Math.Pow(p.X - location.X, 2) + Math.Pow(p.Y - location.Y, 2));
            if (dist < best)
            {
                best = dist;
                nearest = hole;
            }
        }
        return best <= 12 ? nearest : null;
    }

    private DesignInput? CurrentInput() => _design?.Input ?? _sectionInput;

    private bool HasAnyDamageDisplayOption() =>
        HasDisplayOption(CanvasDisplayOptions.DamageCut) ||
        HasDisplayOption(CanvasDisplayOptions.DamageProduction) ||
        HasDisplayOption(CanvasDisplayOptions.DamageContour) ||
        HasDisplayOption(CanvasDisplayOptions.DamageEnvelope);

    private void DrawDamagePrediction(Graphics graphics, BlastDesign design, Func<double, double, PointF> map)
    {
        Dictionary<HoleGroupType, double> radii = design.PredictedOutcomes.Damage.GroupRadii
            .Where(r => r.DamageRadiusM > 0)
            .ToDictionary(r => r.Group, r => r.DamageRadiusM);
        if (radii.Count == 0) return;

        bool envelope = HasDisplayOption(CanvasDisplayOptions.DamageEnvelope);
        // UI-24: Winding, not the default Alternate (even-odd), so overlapping circles union instead of punching holes in the fill.
        using GraphicsPath envelopePath = new(FillMode.Winding);
        foreach (BlastHole hole in design.Pattern.Holes.Where(h => !h.IsEmpty && h.ChargeKg > 0))
        {
            if (!radii.TryGetValue(hole.Group, out double radiusM) || !DamageGroupEnabled(hole.Group, envelope)) continue;
            PointF center = map(hole.X, hole.Y);
            float radius = Math.Max(1f, (float)(radiusM * _scale));
            RectangleF circle = new(center.X - radius, center.Y - radius, 2 * radius, 2 * radius);
            envelopePath.AddEllipse(circle);

            if (!envelope)
            {
                using Pen pen = new(Color.FromArgb(125, DamageGroupColor(hole.Group)), 1.1f)
                {
                    DashStyle = DashStyle.Dash
                };
                graphics.DrawEllipse(pen, circle);
            }
        }

        if (envelope && envelopePath.PointCount > 0)
        {
            using Region region = new(envelopePath);
            using Brush fill = new SolidBrush(Color.FromArgb(28, 205, 73, 45));
            graphics.FillRegion(fill, region);
            using Pen outline = new(Color.FromArgb(150, 175, 55, 35), 1.3f) { DashStyle = DashStyle.Dash };
            graphics.DrawPath(outline, envelopePath);
        }
    }

    private bool DamageGroupEnabled(HoleGroupType group, bool envelope) => group switch
    {
        HoleGroupType.Cut => envelope || HasDisplayOption(CanvasDisplayOptions.DamageCut),
        HoleGroupType.Contour => envelope || HasDisplayOption(CanvasDisplayOptions.DamageContour),
        HoleGroupType.Stoping or HoleGroupType.Auxiliary or HoleGroupType.Lifter =>
            envelope || HasDisplayOption(CanvasDisplayOptions.DamageProduction),
        _ => false
    };

    private static Color DamageGroupColor(HoleGroupType group) => group switch
    {
        HoleGroupType.Cut => Color.FromArgb(200, 45, 45),
        HoleGroupType.Contour => Color.FromArgb(24, 130, 72),
        HoleGroupType.Lifter => Color.FromArgb(38, 85, 170),
        _ => Color.FromArgb(190, 125, 20)
    };

    private PointF WorldToScreen(double x, double y, GeometryResult g) =>
        new(_pan.X + (float)(x * _scale), _pan.Y - (float)(y * _scale));

    private PointF ScreenToWorld(Point point, GeometryResult g) =>
        new((point.X - _pan.X) / _scale, (float)(-(point.Y - _pan.Y) / _scale));

    private bool SectionPanesVisible => (SheetFurnitureEnabled || _sectionViewEnabled) && _design is not null && _viewMode == CanvasViewMode.Pattern;

    private Rectangle MainDrawingArea()
    {
        int titleBlockReserve = SheetFurnitureEnabled && _design is not null ? TitleBlockH + SectionPaneGap : 0;
        int rightReserve = SectionPanesVisible ? (SheetFurnitureEnabled ? CrossSvW : ModernSectionRightW) + SectionPaneGap : 0;
        int bottomReserve = (SectionPanesVisible ? (SheetFurnitureEnabled ? HorizSvH : ModernSectionBottomH) + SectionPaneGap : 0) + titleBlockReserve;
        int width = Math.Max(80, ClientSize.Width - RulerLeft - rightReserve);
        int height = Math.Max(80, ClientSize.Height - RulerTop - bottomReserve);
        return new Rectangle(RulerLeft, RulerTop, width, height);
    }

    private double? CurrentMeasuredLength()
    {
        if (_measureStartWorld is null || _measureEndWorld is null) return null;
        double dx = _measureEndWorld.Value.X - _measureStartWorld.Value.X;
        double dy = _measureEndWorld.Value.Y - _measureStartWorld.Value.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private void DrawScreenGrid(Graphics g)
    {
        Rectangle drawingArea = MainDrawingArea();
        using Pen minor = new(Color.FromArgb(226, 226, 226));
        using Pen major = new(Color.FromArgb(190, 190, 190));
        for (int x = drawingArea.Left; x < drawingArea.Right; x += 24) g.DrawLine(x % 120 == 0 ? major : minor, x, drawingArea.Top, x, drawingArea.Bottom);
        for (int y = drawingArea.Top; y < drawingArea.Bottom; y += 24) g.DrawLine(y % 120 == 0 ? major : minor, drawingArea.Left, y, drawingArea.Right, y);
    }

    private void DrawWorldGrid(Graphics graphics, GeometryResult geometry)
    {
        Rectangle drawingArea = MainDrawingArea();
        if (drawingArea.Width <= 0 || drawingArea.Height <= 0) return;

        Region previousClip = graphics.Clip;
        graphics.SetClip(drawingArea);
        using Pen minor = new(ActivePalette.GridMinor);
        using Pen major = new(ActivePalette.GridMajor);
        using Pen zero = new(ActivePalette.GridZero) { DashStyle = DashStyle.Dot };

        double majorStep = NiceRulerStep(Math.Max(0.05, 52.0 / Math.Max(1.0, _scale)));
        double minorStep = majorStep / 5.0;
        (double xMin, double xMax, double yMin, double yMax) = VisibleWorldBounds(geometry);

        double startX = Math.Floor(xMin / minorStep) * minorStep;
        for (double x = startX; x <= xMax + minorStep; x += minorStep)
        {
            PointF top = WorldToScreen(x, yMax, geometry);
            PointF bottom = WorldToScreen(x, yMin, geometry);
            Pen pen = Math.Abs(x) <= minorStep * 0.02 ? zero : IsMultiple(x, majorStep) ? major : minor;
            graphics.DrawLine(pen, top.X, drawingArea.Top, bottom.X, drawingArea.Bottom);
        }

        double startY = Math.Floor(yMin / minorStep) * minorStep;
        for (double y = startY; y <= yMax + minorStep; y += minorStep)
        {
            PointF left = WorldToScreen(xMin, y, geometry);
            PointF right = WorldToScreen(xMax, y, geometry);
            Pen pen = Math.Abs(y) <= minorStep * 0.02 ? zero : IsMultiple(y, majorStep) ? major : minor;
            graphics.DrawLine(pen, drawingArea.Left, left.Y, drawingArea.Right, right.Y);
        }

        graphics.Clip = previousClip;
    }

    private (double XMin, double XMax, double YMin, double YMax) VisibleWorldBounds(GeometryResult geometry)
    {
        Rectangle drawingArea = MainDrawingArea();
        PointF topLeft = ScreenToWorld(new Point(drawingArea.Left, drawingArea.Top), geometry);
        PointF bottomRight = ScreenToWorld(new Point(drawingArea.Right, drawingArea.Bottom), geometry);
        return (
            Math.Min(topLeft.X, bottomRight.X),
            Math.Max(topLeft.X, bottomRight.X),
            Math.Min(topLeft.Y, bottomRight.Y),
            Math.Max(topLeft.Y, bottomRight.Y)
        );
    }

    private void DrawRulers(Graphics graphics, GeometryResult geometry)
    {
        Rectangle drawingArea = MainDrawingArea();
        Rectangle top = new(RulerLeft, 0, Math.Max(0, drawingArea.Width), RulerTop);
        Rectangle left = new(0, RulerTop, RulerLeft, Math.Max(0, drawingArea.Height));
        using Brush background = new SolidBrush(ActivePalette.RulerBack);
        using Pen border = new(ActivePalette.RulerBorder);
        using Pen major = new(ActivePalette.RulerMajor);
        using Pen minor = new(ActivePalette.RulerMinor);
        graphics.FillRectangle(background, top);
        graphics.FillRectangle(background, left);
        graphics.DrawLine(border, RulerLeft, RulerTop - 1, drawingArea.Right, RulerTop - 1);
        graphics.DrawLine(border, RulerLeft - 1, RulerTop, RulerLeft - 1, drawingArea.Bottom);
        graphics.DrawRectangle(border, 0, 0, RulerLeft - 1, RulerTop - 1);

        double step = NiceRulerStep(Math.Max(0.05, Math.Max(52.0, RulerLabelHeight * 3.5) / Math.Max(1.0, _scale)));
        double minorStep = step / 5.0;
        DrawTopRuler(graphics, geometry, step, minorStep, major, minor);
        DrawLeftRuler(graphics, geometry, step, minorStep, major, minor);
        TextRenderer.DrawText(graphics, "m", Font7, new Rectangle(0, 0, RulerLeft - 2, RulerTop - 2), ActivePalette.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private void DrawTopRuler(Graphics graphics, GeometryResult geometry, double majorStep, double minorStep, Pen major, Pen minor)
    {
        Rectangle drawingArea = MainDrawingArea();
        double xMin = ScreenToWorld(new Point(drawingArea.Left, drawingArea.Top), geometry).X;
        double xMax = ScreenToWorld(new Point(drawingArea.Right, drawingArea.Top), geometry).X;
        double start = Math.Floor(xMin / minorStep) * minorStep;
        using Font font = new("Segoe UI", 7);
        for (double x = start; x <= xMax + minorStep; x += minorStep)
        {
            PointF p = WorldToScreen(x, 0, geometry);
            if (p.X < drawingArea.Left || p.X > drawingArea.Right) continue;
            bool isMajor = IsMultiple(x, majorStep);
            int tick = isMajor ? 8 : 4;
            graphics.DrawLine(isMajor ? major : minor, p.X, RulerTop - 1, p.X, RulerTop - 1 - tick);
            if (isMajor)
            {
                string label = FormatRuler(x, majorStep);
                int labelWidth = TextRenderer.MeasureText(label, font, Size.Empty, TextFormatFlags.NoPadding).Width;
                if (p.X - labelWidth / 2f < RulerLeft + 2) continue; // keep clear of the corner box
                TextRenderer.DrawText(graphics, label, font, new Rectangle((int)p.X - 40, 1, 80, RulerLabelHeight), ActivePalette.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            }
        }
    }

    private void DrawLeftRuler(Graphics graphics, GeometryResult geometry, double majorStep, double minorStep, Pen major, Pen minor)
    {
        Rectangle drawingArea = MainDrawingArea();
        double yTop = ScreenToWorld(new Point(drawingArea.Left, drawingArea.Top), geometry).Y;
        double yBottom = ScreenToWorld(new Point(drawingArea.Left, drawingArea.Bottom), geometry).Y;
        double yMin = Math.Min(yBottom, yTop);
        double yMax = Math.Max(yBottom, yTop);
        double start = Math.Floor(yMin / minorStep) * minorStep;
        using Font font = new("Segoe UI", 7);
        for (double y = start; y <= yMax + minorStep; y += minorStep)
        {
            PointF p = WorldToScreen(0, y, geometry);
            if (p.Y < drawingArea.Top || p.Y > drawingArea.Bottom) continue;
            bool isMajor = IsMultiple(y, majorStep);
            int tick = isMajor ? 8 : 4;
            graphics.DrawLine(isMajor ? major : minor, RulerLeft - 1, p.Y, RulerLeft - 1 - tick, p.Y);
            if (isMajor)
            {
                string label = FormatRuler(y, majorStep);
                TextRenderer.DrawText(graphics, label, font, new Rectangle(1, (int)p.Y - RulerLabelHeight / 2, RulerLeft - 10, RulerLabelHeight), ActivePalette.Text, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }

    private static double NiceRulerStep(double target)
    {
        double exponent = Math.Pow(10, Math.Floor(Math.Log10(target)));
        double scaled = target / exponent;
        double nice = scaled <= 1 ? 1 : scaled <= 2 ? 2 : scaled <= 5 ? 5 : 10;
        return nice * exponent;
    }

    private static bool IsMultiple(double value, double step)
    {
        if (step <= 0) return false;
        double nearest = Math.Round(value / step) * step;
        return Math.Abs(value - nearest) <= step * 0.02;
    }

    private static string FormatRuler(double value, double step) =>
        Math.Abs(value) < step * 0.02 ? "0" : value.ToString(step < 1 ? "0.##" : "0", System.Globalization.CultureInfo.InvariantCulture);

    private static void DrawOutline(Graphics graphics, DesignInput input, Func<double, double, PointF> map)
    {
        using Pen pen = new(Color.Black, 2);
        TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
        if (profile.SampledBoundary.Count >= 3)
        {
            PointF[] mapped = profile.SampledBoundary.Select(p => map(p.X, p.Y)).ToArray();
            graphics.DrawPolygon(pen, mapped);
            return;
        }
    }

    private static void DrawSectionAxes(Graphics graphics, DesignInput input, GeometryResult g, Func<double, double, PointF> map)
    {
        TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
        double minX = profile.Parameters.GetValueOrDefault("MinX", -g.Width / 2.0);
        double maxX = profile.Parameters.GetValueOrDefault("MaxX", g.Width / 2.0);
        double minY = profile.Parameters.GetValueOrDefault("MinY", -g.Height / 2.0);
        double maxY = profile.Parameters.GetValueOrDefault("MaxY", g.Height / 2.0);
        double axisPadding = Math.Max(0.25, Math.Max(g.Width, g.Height) * 0.04);
        using Pen clPen = new(Color.FromArgb(25, 105, 190), 1.4f) { DashStyle = DashStyle.Dash };
        using Pen zeroPen = new(Color.FromArgb(120, 135, 150), 1.0f) { DashStyle = DashStyle.Dot };
        graphics.DrawLine(zeroPen, map(minX - axisPadding, 0), map(maxX + axisPadding, 0));
        graphics.DrawLine(clPen, map(0, minY - axisPadding), map(0, maxY + axisPadding));
        TextRenderer.DrawText(graphics, "CL", Font7Bold, Point.Round(map(0.08, maxY + axisPadding * 0.55)), Color.FromArgb(25, 105, 190));
    }


    private void DrawMeasurement(Graphics graphics, GeometryResult g, Func<double, double, PointF> map)
    {
        if (_measureStartWorld is null) return;
        PointF start = map(_measureStartWorld.Value.X, _measureStartWorld.Value.Y);
        PointF end = _measureEndWorld is null ? start : map(_measureEndWorld.Value.X, _measureEndWorld.Value.Y);
        using Pen pen = new(Color.FromArgb(200, 55, 35), 2) { DashStyle = DashStyle.Dash };
        using Brush brush = new SolidBrush(Color.FromArgb(200, 55, 35));
        graphics.DrawLine(pen, start, end);
        graphics.FillEllipse(brush, start.X - 4, start.Y - 4, 8, 8);
        graphics.FillEllipse(brush, end.X - 4, end.Y - 4, 8, 8);
        double? length = CurrentMeasuredLength();
        if (length is not null)
        {
            Rectangle label = new((int)((start.X + end.X) / 2) + 6, (int)((start.Y + end.Y) / 2) - 18, 120, 22);
            using Brush background = new SolidBrush(Color.FromArgb(255, 250, 225));
            graphics.FillRectangle(background, label);
            graphics.DrawRectangle(Pens.DarkGoldenrod, label);
            TextRenderer.DrawText(graphics, $"{length.Value:F3} m", Font8, label, Color.Black, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
    }

    private void AddDraftPoint(PointF point)
    {
        _draftPoints.Add(point);
        int required = RequiredPointCount(_draftTool);
        if (required > 0 && _draftPoints.Count >= required)
        {
            if (_draftTool == CanvasDraftTool.HoleLine)
            {
                PointF p1 = _draftPoints[0], p2 = _draftPoints[1];
                _draftPoints.Clear();
                _holeLineCursorWorld = null;
                _draftTool = CanvasDraftTool.None;
                Cursor = _measureMode ? Cursors.Cross : Cursors.Default;
                HoleLineCompleted?.Invoke(this, (p1, p2));
            }
            else
            {
                _draftEntities.Add(new DraftEntity(_draftTool, _draftPoints.Take(required).ToList()));
                _draftPoints.Clear();
                ConstructionChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        Invalidate();
    }

    private static int RequiredPointCount(CanvasDraftTool tool) => tool switch
    {
        CanvasDraftTool.Line => 2,
        CanvasDraftTool.Circle => 2,
        CanvasDraftTool.Curve => 3,
        CanvasDraftTool.HoleLine => 2,
        _ => 0
    };

    private void DrawDraftEntities(Graphics graphics, GeometryResult g, Func<double, double, PointF> map)
    {
        using Pen pen = new(Color.FromArgb(55, 95, 150), 2);
        using Pen pendingPen = new(Color.FromArgb(55, 95, 150), 1) { DashStyle = DashStyle.Dash };
        foreach (DraftEntity entity in _draftEntities)
        {
            DrawDraftEntity(graphics, entity, map, pen);
        }
        if (_draftPoints.Count > 0)
        {
            foreach (PointF point in _draftPoints)
            {
                PointF p = map(point.X, point.Y);
                graphics.FillEllipse(Brushes.White, p.X - 4, p.Y - 4, 8, 8);
                graphics.DrawEllipse(pendingPen, p.X - 4, p.Y - 4, 8, 8);
            }
            // Live preview line for HoleLine mode
            if (_draftTool == CanvasDraftTool.HoleLine && _holeLineCursorWorld is not null)
            {
                PointF startPx = map(_draftPoints[0].X, _draftPoints[0].Y);
                PointF cursorPx = map(_holeLineCursorWorld.Value.X, _holeLineCursorWorld.Value.Y);
                graphics.DrawLine(pendingPen, startPx, cursorPx);
            }
        }
    }

    private static void DrawDraftEntity(Graphics graphics, DraftEntity entity, Func<double, double, PointF> map, Pen pen)
    {
        if (entity.Points.Count < 2) return;
        PointF p0 = map(entity.Points[0].X, entity.Points[0].Y);
        PointF p1 = map(entity.Points[1].X, entity.Points[1].Y);
        if (entity.Tool == CanvasDraftTool.Line)
        {
            graphics.DrawLine(pen, p0, p1);
            return;
        }
        if (entity.Tool == CanvasDraftTool.Circle)
        {
            double radius = Math.Sqrt(Math.Pow(entity.Points[1].X - entity.Points[0].X, 2) + Math.Pow(entity.Points[1].Y - entity.Points[0].Y, 2));
            float screenRadius = Math.Abs(map(entity.Points[0].X + radius, entity.Points[0].Y).X - p0.X);
            graphics.DrawEllipse(pen, p0.X - screenRadius, p0.Y - screenRadius, 2 * screenRadius, 2 * screenRadius);
            return;
        }
        if (entity.Tool == CanvasDraftTool.Curve && entity.Points.Count >= 3)
        {
            PointF p2 = map(entity.Points[2].X, entity.Points[2].Y);
            using GraphicsPath path = new();
            path.AddBezier(p0, p1, p1, p2);
            graphics.DrawPath(pen, path);
        }
    }

    private static void DrawDelaySequence(Graphics graphics, BlastDesign design, Func<double, double, PointF> map, CanvasPalette? pal = null)
    {
        List<(string Label, double X, double Y, double Charge, int Count)> groups = design.Pattern.Holes
            .Where(h => !h.IsEmpty && h.ChargeKg > 0)
            .GroupBy(h => h.DelayTimeMs > 0 ? Math.Round(h.DelayTimeMs, 3) : h.DelayNumber)
            .OrderBy(g => g.Key)
            .Select(g => (
                DelayGroupLabel(g),
                g.Average(h => h.X),
                g.Average(h => h.Y),
                g.Sum(h => h.ChargeKg),
                g.Count()))
            .ToList();
        if (groups.Count == 0) return;

        using Font font = new("Segoe UI", 7, FontStyle.Bold);
        using Font stepFont = new("Segoe UI", 6);
        bool dk = pal?.IsDark == true;
        Color chipText = dk ? Color.FromArgb(175, 212, 242) : Color.FromArgb(20, 65, 95);
        Color stepText = dk ? Color.FromArgb(150, 168, 186) : Color.FromArgb(65, 80, 92);
        using Brush fill = new SolidBrush(dk ? Color.FromArgb(40, 52, 66) : Color.FromArgb(248, 252, 255));
        using Brush textBrush = new SolidBrush(Color.FromArgb(20, 65, 95));
        using Pen markerPen = new(dk ? Color.FromArgb(120, 175, 220) : Color.FromArgb(20, 95, 145), 1.4f);
        using Pen linePen = new(dk ? Color.FromArgb(110, 140, 170) : Color.FromArgb(50, 90, 120), 1.6f) { DashStyle = DashStyle.Dash };
        using AdjustableArrowCap cap = new(4, 5);
        linePen.CustomEndCap = cap;

        for (int i = 0; i < groups.Count; i++)
        {
            PointF p = map(groups[i].X, groups[i].Y);
            RectangleF marker = new(p.X - 9, p.Y - 9, 18, 18);
            graphics.FillEllipse(fill, marker);
            graphics.DrawEllipse(markerPen, marker);
            string label = groups[i].Label;
            TextRenderer.DrawText(graphics, label, font, new Rectangle((int)p.X - 17, (int)p.Y - 27, 34, 14), chipText, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);

            if (i == 0) continue;
            PointF previous = map(groups[i - 1].X, groups[i - 1].Y);
            double distance = Math.Sqrt(Math.Pow(p.X - previous.X, 2) + Math.Pow(p.Y - previous.Y, 2));
            if (distance < 18) continue;
            graphics.DrawLine(linePen, previous, p);
            PointF mid = new((previous.X + p.X) / 2f, (previous.Y + p.Y) / 2f);
            string step = $"{groups[i - 1].Label}->{groups[i].Label}";
            TextRenderer.DrawText(graphics, step, stepFont, new Rectangle((int)mid.X - 22, (int)mid.Y - 9, 44, 14), stepText, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        }
    }

    private static string DelayGroupLabel(IEnumerable<BlastHole> holes)
    {
        string[] labels = holes
            .Where(h => !h.IsEmpty)
            .Select(h => string.IsNullOrWhiteSpace(h.DetonatorLabel) ? $"D{h.DelayNumber}" : h.DetonatorLabel.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(label => label, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (labels.Length == 0) return "Relief";
        return labels.Length == 1 ? labels[0] : string.Join("/", labels);
    }

    private static void DrawZoneConnectionLines(Graphics graphics, BlastDesign design, Func<double, double, PointF> map)
    {
        using Pen cutPen = new(Color.FromArgb(120, 195, 60, 60), 1.2f);
        using Pen rowPen = new(Color.FromArgb(110, 120, 128, 138), 1.0f);
        using Pen perimeterPen = new(Color.FromArgb(115, 65, 130, 80), 1.1f);
        using Pen lifterPen = new(Color.FromArgb(130, 55, 95, 190), 1.2f);
        using Pen auxPen = new(Color.FromArgb(105, 130, 85, 155), 1.0f) { DashStyle = DashStyle.Dash };

        foreach (List<BlastHole> stage in CutStageGroups(design.Pattern.Holes))
        {
            DrawConnectedRun(graphics, cutPen, stage, map, close: stage.Count >= 3);
        }

        foreach (List<BlastHole> row in RowGroups(design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Stoping), 0.25))
        {
            DrawSplitRow(graphics, rowPen, row, map);
        }

        foreach (List<BlastHole> row in RowGroups(design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter), 0.25))
        {
            DrawConnectedRun(graphics, lifterPen, row.OrderBy(h => h.X).ToList(), map, close: false);
        }

        foreach (List<BlastHole> run in PerimeterRuns(design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour)))
        {
            DrawConnectedRun(graphics, perimeterPen, run, map, close: false);
        }

        foreach (List<BlastHole> run in PerimeterRuns(design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Auxiliary)))
        {
            DrawConnectedRun(graphics, auxPen, run, map, close: false);
        }
    }

    private static void DrawDimensionChains(Graphics graphics, DesignInput input, GeometryResult g, Func<double, double, PointF> map)
    {
        TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
        double minX = profile.Parameters.GetValueOrDefault("MinX", -g.Width / 2.0);
        double maxX = profile.Parameters.GetValueOrDefault("MaxX", g.Width / 2.0);
        double minY = profile.Parameters.GetValueOrDefault("MinY", -g.Height / 2.0);
        double maxY = profile.Parameters.GetValueOrDefault("MaxY", g.Height / 2.0);

        // Offset: at least 0.55 m from section boundary, scales with section size.
        double gap = Math.Max(0.55, Math.Max(g.Width, g.Height) * 0.07);

        using Pen pen = new(Color.FromArgb(60, 80, 100), 1.0f);
        using Font font = new("Segoe UI", 7.5f, FontStyle.Bold);
        Color text = Color.FromArgb(30, 50, 70);

        // Width dimension — horizontal line above the section
        {
            double yW = maxY + gap;
            PointF a = map(minX, yW);
            PointF b = map(maxX, yW);
            graphics.DrawLine(pen, map(minX, maxY), a);  // left witness line
            graphics.DrawLine(pen, map(maxX, maxY), b);  // right witness line
            graphics.DrawLine(pen, a, b);                 // main dim line
            DrawEndTick(graphics, pen, a, vertical: true, size: 5);
            DrawEndTick(graphics, pen, b, vertical: true, size: 5);
            string label = $"{(int)Math.Round(g.Width * 1000)} mm";
            TextRenderer.DrawText(graphics, label, font, new Point((int)((a.X + b.X) / 2f) - 28, (int)a.Y - 15), text);
        }

        // Height dimension — vertical line to the right of the section
        {
            double xH = maxX + gap;
            PointF a = map(xH, maxY);
            PointF b = map(xH, minY);
            graphics.DrawLine(pen, map(maxX, maxY), a);  // top witness line
            graphics.DrawLine(pen, map(maxX, minY), b);  // bottom witness line
            graphics.DrawLine(pen, a, b);                 // main dim line
            DrawEndTick(graphics, pen, a, vertical: false, size: 5);
            DrawEndTick(graphics, pen, b, vertical: false, size: 5);
            string label = $"{(int)Math.Round(g.Height * 1000)} mm";
            TextRenderer.DrawText(graphics, label, font, new Point((int)a.X + 5, (int)((a.Y + b.Y) / 2f) - 9), text);
        }
    }

    private static void DrawEndTick(Graphics graphics, Pen pen, PointF p, bool vertical, float size)
    {
        if (vertical) graphics.DrawLine(pen, p.X - size, p.Y, p.X + size, p.Y);
        else graphics.DrawLine(pen, p.X, p.Y - size, p.X, p.Y + size);
    }

    private void DrawMovableSectionLines(Graphics graphics, DesignInput input, GeometryResult g, Func<double, double, PointF> map)
    {
        TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
        (double minX, double minY, double maxX, double maxY) = SectionBounds(profile);
        _horizontalSectionY = Math.Round(Math.Clamp(_horizontalSectionY, minY, maxY), 3);
        _verticalSectionX = Math.Round(Math.Clamp(_verticalSectionX, minX, maxX), 3);

        Color horizontalColor = Color.FromArgb(0, 126, 148);
        Color verticalColor = Color.FromArgb(122, 70, 170);
        using Pen haloPen = new(Color.FromArgb(210, 255, 255, 255), 5.2f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        using Pen horizontalPen = new(horizontalColor, 2.0f)
        {
            DashStyle = DashStyle.Dash,
            DashCap = DashCap.Round,
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        using Pen verticalPen = new(verticalColor, 2.0f)
        {
            DashStyle = DashStyle.Dash,
            DashCap = DashCap.Round,
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        using Font font = new("Segoe UI", 7f, FontStyle.Bold);

        PointF h1 = map(minX, _horizontalSectionY);
        PointF h2 = map(maxX, _horizontalSectionY);
        PointF v1 = map(_verticalSectionX, minY);
        PointF v2 = map(_verticalSectionX, maxY);
        graphics.DrawLine(haloPen, h1, h2);
        graphics.DrawLine(haloPen, v1, v2);
        graphics.DrawLine(horizontalPen, h1, h2);
        graphics.DrawLine(verticalPen, v1, v2);

        DrawSectionEndTick(graphics, horizontalPen, h1, verticalTick: true);
        DrawSectionEndTick(graphics, horizontalPen, h2, verticalTick: true);
        DrawSectionEndTick(graphics, verticalPen, v1, verticalTick: false);
        DrawSectionEndTick(graphics, verticalPen, v2, verticalTick: false);

        DrawSectionHandle(graphics, horizontalColor, h1, "H");
        DrawSectionHandle(graphics, horizontalColor, h2, "H");
        DrawSectionHandle(graphics, verticalColor, v1, "V");
        DrawSectionHandle(graphics, verticalColor, v2, "V");

        Rectangle drawingArea = MainDrawingArea();
        DrawSectionTag(graphics, $"H-H  Y={_horizontalSectionY:F2} m", font, horizontalColor,
            new PointF(Math.Min(h1.X, h2.X) + 8, h1.Y - 24), drawingArea);
        DrawSectionTag(graphics, $"V-V  X={_verticalSectionX:F2} m", font, verticalColor,
            new PointF(v2.X + 8, Math.Min(v1.Y, v2.Y) + 8), drawingArea);
    }

    private static void DrawSectionEndTick(Graphics graphics, Pen pen, PointF end, bool verticalTick)
    {
        const float size = 8f;
        if (verticalTick)
        {
            graphics.DrawLine(pen, end.X, end.Y - size, end.X, end.Y + size);
        }
        else
        {
            graphics.DrawLine(pen, end.X - size, end.Y, end.X + size, end.Y);
        }
    }

    private static void DrawSectionHandle(Graphics graphics, Color color, PointF point, string label)
    {
        RectangleF outer = new(point.X - 7, point.Y - 7, 14, 14);
        RectangleF inner = new(point.X - 4, point.Y - 4, 8, 8);
        using SolidBrush outerBrush = new(Color.FromArgb(235, color));
        using SolidBrush innerBrush = new(Color.White);
        using Pen border = new(color, 1.4f);
        graphics.FillEllipse(outerBrush, outer);
        graphics.FillEllipse(innerBrush, inner);
        graphics.DrawEllipse(border, outer);

        using Font font = new("Segoe UI", 5.8f, FontStyle.Bold);
        TextRenderer.DrawText(graphics, label, font,
            Rectangle.Round(new RectangleF(point.X - 6, point.Y - 5, 12, 10)),
            color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private static void DrawSectionTag(Graphics graphics, string text, Font font, Color accent, PointF origin, Rectangle bounds)
    {
        Size textSize = TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding);
        float width = textSize.Width + 12;
        float height = textSize.Height + 7;
        float x = Math.Clamp(origin.X, bounds.Left + 4, Math.Max(bounds.Left + 4, bounds.Right - width - 4));
        float y = Math.Clamp(origin.Y, bounds.Top + 4, Math.Max(bounds.Top + 4, bounds.Bottom - height - 4));
        RectangleF rect = new(x, y, width, height);
        using GraphicsPath path = RoundedRect(rect, 5);
        using SolidBrush fill = new(Color.FromArgb(242, 255, 255, 255));
        using Pen border = new(accent, 1.0f);
        using SolidBrush stripe = new(accent);
        graphics.FillPath(fill, path);
        graphics.DrawPath(border, path);
        graphics.FillRectangle(stripe, rect.X, rect.Y, 4, rect.Height);
        TextRenderer.DrawText(graphics, text, font,
            Rectangle.Round(new RectangleF(rect.X + 8, rect.Y + 3, rect.Width - 10, rect.Height - 4)),
            Color.FromArgb(40, 50, 60),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private static GraphicsPath RoundedRect(RectangleF rect, float radius)
    {
        float diameter = radius * 2f;
        GraphicsPath path = new();
        path.AddArc(rect.Left, rect.Top, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Top, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private bool TryHitSectionLine(Point location, out SectionLineDrag drag)
    {
        drag = SectionLineDrag.None;
        // UI-24: the lines are only drawn while the section panes are visible; a hidden line must not catch clicks.
        if (!SectionPanesVisible || _design is null || !MainDrawingArea().Contains(location)) return false;

        GeometryResult g = GeometryCalculator.Compute(_design.Input);
        TunnelSectionProfile profile = TunnelSectionCatalog.Build(_design.Input);
        (double minX, double minY, double maxX, double maxY) = SectionBounds(profile);
        _horizontalSectionY = Math.Round(Math.Clamp(_horizontalSectionY, minY, maxY), 3);
        _verticalSectionX = Math.Round(Math.Clamp(_verticalSectionX, minX, maxX), 3);

        PointF h1 = WorldToScreen(minX, _horizontalSectionY, g);
        PointF h2 = WorldToScreen(maxX, _horizontalSectionY, g);
        PointF v1 = WorldToScreen(_verticalSectionX, minY, g);
        PointF v2 = WorldToScreen(_verticalSectionX, maxY, g);
        double horizontalDistance = DistanceToSegment(location, h1, h2);
        double verticalDistance = DistanceToSegment(location, v1, v2);
        const double hitPx = 9.0;
        if (horizontalDistance <= hitPx && horizontalDistance <= verticalDistance)
        {
            drag = SectionLineDrag.Horizontal;
            return true;
        }
        if (verticalDistance <= hitPx)
        {
            drag = SectionLineDrag.Vertical;
            return true;
        }
        return false;
    }

    private static double DistanceToSegment(Point p, PointF a, PointF b)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double len2 = dx * dx + dy * dy;
        if (len2 <= 0.0001) return Math.Sqrt(Math.Pow(p.X - a.X, 2) + Math.Pow(p.Y - a.Y, 2));
        double t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2;
        t = Math.Clamp(t, 0, 1);
        double px = a.X + t * dx;
        double py = a.Y + t * dy;
        return Math.Sqrt(Math.Pow(p.X - px, 2) + Math.Pow(p.Y - py, 2));
    }

    private List<BlastHole> SectionSliceHoles(BlastDesign design, bool horizontal)
    {
        double cut = horizontal ? _horizontalSectionY : _verticalSectionX;
        double tolerance = SectionSliceTolerance(design);
        return design.Pattern.Holes
            .Where(h => AxisSegmentDistance(horizontal ? h.Y : h.X, horizontal ? h.BottomY : h.BottomX, cut) <= tolerance)
            .OrderBy(h => horizontal ? h.X : h.Y)
            .ThenBy(h => h.HoleId, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static double SectionSliceTolerance(BlastDesign design) =>
        Math.Max(0.25, design.Input.HoleDiameter / 1000.0 * 8.0);

    private static double AxisSegmentDistance(double a, double b, double value)
    {
        double min = Math.Min(a, b);
        double max = Math.Max(a, b);
        if (value >= min && value <= max) return 0;
        return Math.Min(Math.Abs(value - a), Math.Abs(value - b));
    }

    private void DrawSectionElevation(Graphics graphics, BlastDesign design)
    {
        if (design is null || design.Pattern.Holes.Count == 0) return;
        TunnelSectionProfile section = TunnelSectionCatalog.Build(design.Input);
        (double minX, _, double maxX, _) = SectionBounds(section);
        int svBottom = Height - 6 - TitleBlockH - SectionPaneGap;
        int svTop = svBottom - HorizSvH;
        if (svTop < RulerTop + 50) return; // not enough vertical space

        int svLeft = RulerLeft;
        // Stop before the vertical cross-section strip on the right
        int svRight = Math.Max(svLeft + 80, Width - CrossSvW - SectionPaneGap);

        Rectangle svRect = new(svLeft, svTop, svRight - svLeft, HorizSvH);
        using Brush bg = new SolidBrush(Color.FromArgb(242, 246, 250));
        using Pen outerPen = new(Color.FromArgb(100, 122, 142), 0.9f);
        graphics.FillRectangle(bg, svRect);
        graphics.DrawRectangle(outerPen, svRect);

        using Font labelFont = new("Segoe UI", 6.5f, FontStyle.Bold);
        using Font scaleFont = new("Segoe UI", 6f);
        Color headColor = Color.FromArgb(30, 55, 80);
        Color scaleColor = Color.FromArgb(75, 95, 115);

        TextRenderer.DrawText(graphics, "H-H SECTION — HOLE PROFILE (collar at top, bottom at depth)",
            labelFont, new Rectangle(svLeft + 4, svTop + 2, svRight - svLeft - 8, 12), headColor, TextFormatFlags.Left);

        double tolerance = SectionSliceTolerance(design);
        TextRenderer.DrawText(graphics, $"Cut plane Y={_horizontalSectionY:F2} m, slice +/-{tolerance:F2} m",
            scaleFont, new Rectangle(svLeft + 4, svTop + 13, svRight - svLeft - 8, 11), scaleColor, TextFormatFlags.Left);

        // Draw area inside the band (below header, above outer border)
        int drawTop = svTop + 27;
        int scaleY = svBottom - 14;
        int drawBottom = scaleY - 3;
        int drawH = Math.Max(1, drawBottom - drawTop);

        // Collar baseline
        using Pen collarPen = new(Color.FromArgb(90, 110, 130), 0.8f) { DashStyle = DashStyle.Dot };
        graphics.DrawLine(collarPen, svLeft + 2, drawTop, svRight - 2, drawTop);

        // Depth scale: label at 0 m and at max advance
        List<BlastHole> sectionHoles = SectionSliceHoles(design, horizontal: true);
        TextRenderer.DrawText(graphics, $"{sectionHoles.Count} holes in slice",
            scaleFont, new Rectangle(svRight - 92, svTop + 13, 88, 11), scaleColor, TextFormatFlags.Right);
        double maxDepth = Math.Max(0.5, design.Pattern.Holes.Max(h => h.BottomAdvance > 0 ? h.BottomAdvance : h.Length));
        TextRenderer.DrawText(graphics, "0 m", scaleFont, new Rectangle(svLeft + 3, drawTop + 1, 24, 10), scaleColor, TextFormatFlags.Left);
        TextRenderer.DrawText(graphics, $"{maxDepth:F1} m", scaleFont, new Rectangle(svLeft + 3, drawBottom - 10, 28, 10), scaleColor, TextFormatFlags.Left);

        // One midpoint depth label
        double midDepth = maxDepth / 2.0;
        int midY = drawTop + drawH / 2;
        using Pen midPen = new(Color.FromArgb(60, 100, 120, 140), 0.7f) { DashStyle = DashStyle.Dot };
        graphics.DrawLine(midPen, svLeft + 30, midY, svRight - 2, midY);
        TextRenderer.DrawText(graphics, $"{midDepth:F1}", scaleFont, new Rectangle(svLeft + 3, midY - 5, 26, 10), scaleColor, TextFormatFlags.Left);

        int xPlotLeft = svLeft + 32;
        int xPlotRight = svRight - 4;
        double xScale = (xPlotRight - xPlotLeft) / Math.Max(0.1, maxX - minX);
        int MapSectionX(double x) => xPlotLeft + (int)Math.Round((x - minX) * xScale);
        DrawHorizontalSectionScale(graphics, xPlotLeft, xPlotRight, scaleY, minX, maxX, scaleFont, scaleColor);

        if (sectionHoles.Count == 0)
        {
            TextRenderer.DrawText(graphics, "No holes intersect this horizontal section slice. Drag the H section line on the face.",
                scaleFont, new Rectangle(xPlotLeft + 8, drawTop + 8, xPlotRight - xPlotLeft - 16, 28),
                Color.FromArgb(110, 80, 65), TextFormatFlags.Left | TextFormatFlags.WordBreak);
            return;
        }

        // Draw each hole trace using fixed section-view scaling, independent of canvas pan/zoom.
        foreach (BlastHole hole in sectionHoles)
        {
            double holeDepth = hole.BottomAdvance > 0 ? hole.BottomAdvance : hole.Length;
            if (holeDepth <= 0) continue;

            int sx1 = MapSectionX(hole.X);
            int sx2 = MapSectionX(hole.BottomX);
            int sy1 = drawTop;
            int sy2 = drawTop + (int)(holeDepth / maxDepth * drawH);

            // Clip to section view x bounds
            if (sx1 < xPlotLeft || sx1 > xPlotRight) continue;
            sx2 = Math.Clamp(sx2, xPlotLeft, xPlotRight);

            Color c = GroupColor(hole.Group);
            using Pen holePen = new(Color.FromArgb(180, c.R, c.G, c.B), hole.IsEmpty ? 0.8f : 1.1f);
            if (hole.IsEmpty) holePen.DashStyle = DashStyle.Dot;
            graphics.DrawLine(holePen, sx1, sy1, sx2, Math.Clamp(sy2, drawTop, drawBottom));
            using SolidBrush dot = new(c);
            graphics.FillEllipse(dot, sx1 - 2, sy1 - 2, 4, 4);
            if (sectionHoles.Count <= 36)
            {
                TextRenderer.DrawText(graphics, hole.HoleId, scaleFont,
                    new Rectangle(sx1 - 12, sy1 + 3, 28, 10), Color.FromArgb(45, 55, 65),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            }
        }
    }

    private static void DrawHorizontalSectionScale(Graphics graphics, int xPlotLeft, int xPlotRight, int y, double minX, double maxX, Font font, Color color)
    {
        using Pen axisPen = new(Color.FromArgb(100, 122, 142), 0.8f);
        graphics.DrawLine(axisPen, xPlotLeft, y, xPlotRight, y);
        double span = Math.Max(0.1, maxX - minX);
        double step = NiceRulerStep(span / Math.Max(2.0, (xPlotRight - xPlotLeft) / 85.0));
        double start = Math.Ceiling(minX / step) * step;
        for (double x = start; x <= maxX + step * 0.02; x += step)
        {
            int sx = xPlotLeft + (int)Math.Round((x - minX) / span * (xPlotRight - xPlotLeft));
            graphics.DrawLine(axisPen, sx, y, sx, y + 4);
            string label = FormatRuler(x, step);
            TextRenderer.DrawText(graphics, label, font, new Rectangle(sx - 24, y + 3, 48, 10), color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        }
        TextRenderer.DrawText(graphics, "X m", font, new Rectangle(xPlotRight - 28, y - 11, 28, 10), color,
            TextFormatFlags.Right | TextFormatFlags.NoPadding);
    }

    private void DrawVerticalSection(Graphics graphics, BlastDesign design)
    {
        if (design is null || design.Pattern.Holes.Count == 0) return;
        TunnelSectionProfile section = TunnelSectionCatalog.Build(design.Input);
        (_, double minY, _, double maxY) = SectionBounds(section);
        // Strip occupies the right edge, below the on-sheet legend/delay table, down to just
        // above the horizontal section.
        int vsRight = Width - 6;
        int vsLeft  = vsRight - CrossSvW;
        int vsTop    = RulerTop + 4 + LegendTableH + SectionPaneGap;
        // Bottom: just above where the horizontal section (and title block below it) will start
        int horizSvTop = Height - 6 - TitleBlockH - SectionPaneGap - HorizSvH;
        int vsBottom = Math.Max(vsTop + 50, horizSvTop - 8);
        if (vsBottom - vsTop < 50) return;

        Rectangle vsRect = new(vsLeft, vsTop, CrossSvW, vsBottom - vsTop);
        using Brush bg = new SolidBrush(Color.FromArgb(242, 246, 250));
        using Pen border = new(Color.FromArgb(100, 122, 142), 0.9f);
        graphics.FillRectangle(bg, vsRect);
        graphics.DrawRectangle(border, vsRect);

        using Font labelFont = new("Segoe UI", 6f, FontStyle.Bold);
        using Font scaleFont = new("Segoe UI", 6f);
        Color headColor  = Color.FromArgb(30, 55, 80);
        Color scaleColor = Color.FromArgb(75, 95, 115);

        TextRenderer.DrawText(graphics, "V-V SECTION — ELEV. vs DEPTH", labelFont,
            new Rectangle(vsLeft + 2, vsTop + 2, CrossSvW - 4, 11), headColor, TextFormatFlags.Left);
        double tolerance = SectionSliceTolerance(design);
        TextRenderer.DrawText(graphics, $"X={_verticalSectionX:F2}m +/-{tolerance:F2}",
            scaleFont, new Rectangle(vsLeft + 2, vsTop + 13, CrossSvW - 4, 10), scaleColor, TextFormatFlags.Left);

        // Collar reference line (vertical dashed, at x = collar depth = 0)
        int collarX = vsLeft + 4;
        using Pen collarPen = new(Color.FromArgb(90, 110, 130), 0.8f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
        graphics.DrawLine(collarPen, collarX, vsTop + 26, collarX, vsBottom - 2);

        // Depth scale: 0 at left, max at right
        double maxDepth = Math.Max(0.5, design.Pattern.Holes.Max(h => h.BottomAdvance > 0 ? h.BottomAdvance : h.Length));
        TextRenderer.DrawText(graphics, "0",                scaleFont, new Rectangle(vsLeft + 5,       vsTop + 13, 14, 10), scaleColor, TextFormatFlags.Left);
        TextRenderer.DrawText(graphics, $"{maxDepth:F1}m",  scaleFont, new Rectangle(vsRight - 28,     vsTop + 13, 28, 10), scaleColor, TextFormatFlags.Right);

        int drawLeft  = collarX;
        int drawRight = vsRight - 4;
        int drawWidth = Math.Max(1, drawRight - drawLeft);
        int yPlotTop = vsTop + 38;
        int yPlotBottom = vsBottom - 3;
        double yScale = (yPlotBottom - yPlotTop) / Math.Max(0.1, maxY - minY);
        int MapSectionY(double y) => yPlotBottom - (int)Math.Round((y - minY) * yScale);
        List<BlastHole> sectionHoles = SectionSliceHoles(design, horizontal: false);
        TextRenderer.DrawText(graphics, $"{sectionHoles.Count} holes",
            scaleFont, new Rectangle(vsRight - 52, vsTop + 26, 48, 10), scaleColor, TextFormatFlags.Right);
        if (sectionHoles.Count == 0)
        {
            TextRenderer.DrawText(graphics, "No holes in slice. Drag V section line.",
                scaleFont, new Rectangle(vsLeft + 6, yPlotTop + 8, CrossSvW - 12, 34),
                Color.FromArgb(110, 80, 65), TextFormatFlags.Left | TextFormatFlags.WordBreak);
            return;
        }

        foreach (BlastHole hole in sectionHoles)
        {
            double holeDepth = hole.BottomAdvance > 0 ? hole.BottomAdvance : hole.Length;
            if (holeDepth <= 0) continue;

            // Map face Y → screen Y (same pan/scale as the face view)
            int sy1 = MapSectionY(hole.Y);                            // collar screen Y
            double toeY = hole.BottomAdvance > 0 ? hole.BottomY : hole.Y;
            int sy2 = MapSectionY(toeY);                               // toe screen Y

            // Collar starts at zero depth (left edge of strip), toe at its advance
            int sx1 = drawLeft;
            int sx2 = drawLeft + (int)(holeDepth / maxDepth * drawWidth);

            // Clip to strip bounds; skip holes whose collars fall outside the strip height
            if (sy1 < yPlotTop || sy1 > yPlotBottom) continue;
            sy2 = Math.Clamp(sy2, yPlotTop, yPlotBottom);
            sx2 = Math.Clamp(sx2, drawLeft, drawRight);

            Color c = GroupColor(hole.Group);
            using Pen holePen = new(Color.FromArgb(180, c.R, c.G, c.B), hole.IsEmpty ? 0.8f : 1.1f);
            if (hole.IsEmpty) holePen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dot;
            graphics.DrawLine(holePen, sx1, sy1, sx2, sy2);
            using SolidBrush dot = new(c);
            graphics.FillEllipse(dot, sx1 - 2, sy1 - 2, 4, 4);
            if (sectionHoles.Count <= 28)
            {
                TextRenderer.DrawText(graphics, hole.HoleId, scaleFont,
                    new Rectangle(sx1 + 3, sy1 - 5, 34, 10), Color.FromArgb(45, 55, 65),
                    TextFormatFlags.Left | TextFormatFlags.NoPadding);
            }
        }
    }

    private static (double MinX, double MinY, double MaxX, double MaxY) SectionBounds(TunnelSectionProfile section)
    {
        IReadOnlyList<ProfilePoint> points = section.SampledBoundary;
        if (points.Count == 0)
        {
            return (-section.Width / 2.0, -section.Height / 2.0, section.Width / 2.0, section.Height / 2.0);
        }

        return (
            points.Min(p => p.X),
            points.Min(p => p.Y),
            points.Max(p => p.X),
            points.Max(p => p.Y));
    }

    /// <summary>On-sheet legend + delay table (UI_REDESIGN_SPEC_V2.md sec. 4/6, DoED Fig. 6-12
    /// style): hole type | symbol | delay label(s) | kg/hole | total kg | detonators. Sits in the
    /// top of the right-hand column, above the V-V section pane.</summary>
    private void DrawLegendTable(Graphics graphics, BlastDesign? design)
    {
        if (design is null || design.Pattern.Holes.Count == 0) return;

        int right = Width - 6;
        int left = right - CrossSvW;
        int top = RulerTop + 4;
        int height = LegendTableH;
        if (left < RulerLeft || height < 40) return;

        Rectangle box = new(left, top, CrossSvW, height);
        using Brush bg = new SolidBrush(Color.FromArgb(248, 250, 252));
        using Pen outerPen = new(Color.FromArgb(88, 108, 128), 1.2f);
        graphics.FillRectangle(bg, box);
        graphics.DrawRectangle(outerPen, box);

        using Font headFont = new("Segoe UI", 6.5f, FontStyle.Bold);
        using Font rowFont = new("Segoe UI", 6f);
        Color headColor = Color.FromArgb(30, 55, 80);
        Color rowColor = Color.FromArgb(30, 40, 50);

        TextRenderer.DrawText(graphics, "LEGEND / DELAY TABLE", headFont,
            new Rectangle(left + 3, top + 2, CrossSvW - 6, 12), headColor, TextFormatFlags.Left);

        HoleGroupType[] order = [HoleGroupType.Cut, HoleGroupType.Empty, HoleGroupType.Stoping,
            HoleGroupType.Contour, HoleGroupType.Auxiliary, HoleGroupType.Lifter];
        int rowY = top + 15;
        int rowH = Math.Max(12, (height - 17) / order.Length);
        foreach (HoleGroupType group in order)
        {
            List<BlastHole> holes = [.. design.Pattern.Holes.Where(h => h.Group == group)];
            if (holes.Count == 0) continue;

            Color c = GroupColor(group);
            using Brush symBrush = new SolidBrush(group == HoleGroupType.Empty ? Color.White : c);
            using Pen symPen = new(c, 1.3f);
            int symY = rowY + rowH / 2 - 3;
            if (group == HoleGroupType.Lifter)
            {
                graphics.FillRectangle(symBrush, left + 3, symY, 6, 6);
                graphics.DrawRectangle(symPen, left + 3, symY, 6, 6);
            }
            else
            {
                graphics.FillEllipse(symBrush, left + 3, symY, 6, 6);
                graphics.DrawEllipse(symPen, left + 3, symY, 6, 6);
            }

            double totalKg = holes.Sum(h => h.ChargeKg);
            double avgKg = holes.Count > 0 ? totalKg / holes.Count : 0;
            string delays = string.Join(",", holes.Select(h => h.DelayNumber).Distinct().OrderBy(n => n).Take(4));
            string label = $"{GroupShortName(group)} {holes.Count}h D{delays}";
            string kgLabel = $"{avgKg:F1}/{totalKg:F0}kg";

            TextRenderer.DrawText(graphics, label, rowFont,
                new Rectangle(left + 12, rowY, CrossSvW - 15, rowH), rowColor, TextFormatFlags.Left | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(graphics, kgLabel, rowFont,
                new Rectangle(left + 12, rowY + Math.Min(9, rowH - 9), CrossSvW - 15, rowH), rowColor, TextFormatFlags.Left | TextFormatFlags.NoPadding);
            rowY += rowH;
        }
    }

    private static string GroupShortName(HoleGroupType group) => group switch
    {
        HoleGroupType.Cut => "CUT",
        HoleGroupType.Empty => "RELIEF",
        HoleGroupType.Stoping => "STOPE",
        HoleGroupType.Contour => "CONTOUR",
        HoleGroupType.Auxiliary => "AUX",
        HoleGroupType.Lifter => "LIFTER",
        _ => group.ToString().ToUpperInvariant()
    };

    private void DrawTitleBlock(Graphics graphics)
    {
        if (_design is null) return;
        const int W = 388;
        const int H = TitleBlockH;
        int bx = Width - W - 6;
        int by = Height - H - 6;
        if (by < RulerTop + 10 || bx < RulerLeft) return;

        Rectangle box = new(bx, by, W, H);
        using Brush bg = new SolidBrush(Color.FromArgb(248, 250, 252));
        using Pen outerPen = new(Color.FromArgb(88, 108, 128), 1.2f);
        using Pen innerPen = new(Color.FromArgb(168, 185, 198), 0.8f);
        graphics.FillRectangle(bg, box);
        graphics.DrawRectangle(outerPen, box);

        int rowH = H / 4;

        // Horizontal row dividers
        for (int row = 1; row < 4; row++)
            graphics.DrawLine(innerPen, bx + 1, by + row * rowH, bx + W - 1, by + row * rowH);

        // Vertical column dividers per row
        graphics.DrawLine(innerPen, bx + W / 2, by + 1, bx + W / 2, by + rowH);          // row 1: 2 cols
        graphics.DrawLine(innerPen, bx + 130, by + rowH, bx + 130, by + rowH * 2);        // row 2
        graphics.DrawLine(innerPen, bx + 260, by + rowH, bx + 260, by + rowH * 2);
        graphics.DrawLine(innerPen, bx + 150, by + rowH * 2, bx + 150, by + rowH * 3);   // row 3
        graphics.DrawLine(innerPen, bx + 265, by + rowH * 2, bx + 265, by + rowH * 3);
        graphics.DrawLine(innerPen, bx + 320, by + rowH * 2, bx + 320, by + rowH * 3);
        graphics.DrawLine(innerPen, bx + 130, by + rowH * 3, bx + 130, by + H - 1);      // row 4
        graphics.DrawLine(innerPen, bx + 260, by + rowH * 3, bx + 260, by + H - 1);

        DesignInput d = _design.Input;
        string method = _design.CutMethodUsed == CutMethod.Wedge ? "V-Cut / Holmberg" : _design.CutMethodUsed == CutMethod.SmallReliefParallel ? "Parallel cut, same-size relief holes" : "NTNU Parallel Cut";
        string scale = $"~1:{(int)Math.Round(1000.0 / Math.Max(1, _scale))}";
        string dateStr = _design.ComputedAt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        string section = $"W {d.Width:F2} × H {d.Height:F2} m ({_design.FaceArea:F1} m²)";

        using Font hf = new("Segoe UI", 6f);
        using Font vf = new("Segoe UI", 7f, FontStyle.Bold);
        Color hc = Color.FromArgb(80, 100, 120);
        Color vc = Color.FromArgb(20, 40, 60);
        const int p = 3;

        // Row 1: Project | Tunnel
        DrawTbCell(graphics, hf, vf, hc, vc, bx + p, by + p, W / 2 - p * 2, rowH - p * 2, "PROJECT", d.ProjectName);
        DrawTbCell(graphics, hf, vf, hc, vc, bx + W / 2 + p, by + p, W / 2 - p * 2 - 1, rowH - p * 2, "TUNNEL / SHAFT", d.TunnelName);
        // Row 2: Chainage | Drawing+Rev | Status
        DrawTbCell(graphics, hf, vf, hc, vc, bx + p, by + rowH + p, 130 - p * 2, rowH - p * 2, "CHAINAGE", d.Chainage);
        DrawTbCell(graphics, hf, vf, hc, vc, bx + 130 + p, by + rowH + p, 130 - p * 2, rowH - p * 2, "DRAWING NO.", $"{d.DrawingNo} Rev.{d.Revision}");
        DrawTbCell(graphics, hf, vf, hc, vc, bx + 260 + p, by + rowH + p, W - 260 - p * 2 - 1, rowH - p * 2, "STATUS", DesignApproval.ShortStatus(_design));
        // Row 3: Section | Method | Scale | Date
        DrawTbCell(graphics, hf, vf, hc, vc, bx + p, by + rowH * 2 + p, 150 - p * 2, rowH - p * 2, "SECTION", section);
        DrawTbCell(graphics, hf, vf, hc, vc, bx + 150 + p, by + rowH * 2 + p, 115 - p * 2, rowH - p * 2, "METHOD", method);
        DrawTbCell(graphics, hf, vf, hc, vc, bx + 265 + p, by + rowH * 2 + p, 55 - p * 2, rowH - p * 2, "SCALE", scale);
        DrawTbCell(graphics, hf, vf, hc, vc, bx + 320 + p, by + rowH * 2 + p, W - 320 - p * 2 - 1, rowH - p * 2, "DATE", dateStr);
        // Row 4: Prepared | Checked | Approved
        DrawTbCell(graphics, hf, vf, hc, vc, bx + p, by + rowH * 3 + p, 130 - p * 2, rowH - p * 2, "PREPARED BY", d.PreparedBy);
        DrawTbCell(graphics, hf, vf, hc, vc, bx + 130 + p, by + rowH * 3 + p, 130 - p * 2, rowH - p * 2, "CHECKED BY", d.CheckedBy);
        DrawTbCell(graphics, hf, vf, hc, vc, bx + 260 + p, by + rowH * 3 + p, W - 260 - p * 2 - 1, rowH - p * 2, "APPROVED BY", d.ApprovedBy);
    }

    private static void DrawTbCell(Graphics g, Font hFont, Font vFont, Color hColor, Color vColor,
        int x, int y, int w, int h, string header, string value)
    {
        int half = Math.Max(1, h / 2);
        TextRenderer.DrawText(g, header, hFont, new Rectangle(x, y, w, half), hColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, value, vFont, new Rectangle(x, y + half, w, h - half), vColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private void DrawZoneCallouts(Graphics graphics, BlastDesign design, Func<double, double, PointF> map)
    {
        string cutLabel = design.CutMethodUsed == CutMethod.Wedge ? "V-CUT / WEDGE" : "BURN CUT";

        // (group, label, leader-direction-from-anchor-hole)
        (HoleGroupType Group, string Label, double DirX, double DirY)[] callouts =
        [
            (HoleGroupType.Cut,       cutLabel,                   -1.0,  0.0),
            (HoleGroupType.Empty,     "EMPTY / RELIEF HOLES",     -1.0,  0.6),
            (HoleGroupType.Stoping,   "STOPING HOLES",             1.0,  0.0),
            (HoleGroupType.Auxiliary, "LINE CONTOUR (2nd row)",   -1.0,  1.0),
            (HoleGroupType.Contour,   "BLASTING CONTOUR",          0.0,  1.0),
            (HoleGroupType.Lifter,    "LIFTER HOLES",              0.0, -1.0),
        ];

        using Font font = new("Segoe UI", 6.5f, FontStyle.Bold);
        using Pen leaderPen = new(Color.FromArgb(90, 90, 90), 0.8f);
        using Pen boxPen = new(Color.FromArgb(100, 115, 125), 0.8f);

        Rectangle usable = MainDrawingArea();
        List<Rectangle> placed = [];

        foreach (var (groupType, label, dirX, dirY) in callouts)
        {
            List<BlastHole> holes = design.Pattern.Holes.Where(h => h.Group == groupType).ToList();
            if (holes.Count == 0) continue;

            double norm = Math.Sqrt(dirX * dirX + dirY * dirY);
            double ndx = dirX / norm, ndy = dirY / norm;

            // Anchor = hole most extreme in the leader direction
            BlastHole anchor = holes.MaxBy(h => h.X * ndx + h.Y * ndy)!;
            PointF anchorScreen = map(anchor.X, anchor.Y);
            Size ts = TextRenderer.MeasureText(label, font);

            // Try increasing leader distances so callout labels don't overlap each other.
            Rectangle? placedBox = null;
            foreach (double distance in new[] { 0.9, 1.3, 1.7, 2.1 })
            {
                PointF labelScreen = map(anchor.X + ndx * distance, anchor.Y + ndy * distance);
                Rectangle candidate = new(
                    (int)(labelScreen.X - ts.Width / 2f - 3),
                    (int)(labelScreen.Y - ts.Height / 2f - 2),
                    ts.Width + 6, ts.Height + 4);

                if (!usable.Contains(candidate.Location) || candidate.Right > usable.Right || candidate.Bottom > usable.Bottom)
                    continue;
                if (placed.Any(p => p.IntersectsWith(candidate)))
                    continue;

                graphics.DrawLine(leaderPen, anchorScreen, labelScreen);
                placedBox = candidate;
                break;
            }

            if (placedBox is not Rectangle box) continue;
            placed.Add(box);
            using Brush bg = new SolidBrush(Color.FromArgb(245, 250, 245));
            graphics.FillRectangle(bg, box);
            graphics.DrawRectangle(boxPen, box);
            TextRenderer.DrawText(graphics, label, font, box, Color.FromArgb(30, 55, 30),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    /// <summary>Enlarged inset of the cut + first relief ring with burden dims (DoED Fig 6-12
    /// "cut detail"). Drawn bottom-left of the main drawing area, boxed and labelled "DETAIL A".
    private static void DrawCutDetailInset(Graphics graphics, BlastDesign design, Rectangle usable)
    {
        List<BlastHole> cutHoles = [.. design.Pattern.Holes.Where(h => h.Group is HoleGroupType.Cut or HoleGroupType.Empty)];
        if (cutHoles.Count < 2) return;

        double minX = cutHoles.Min(h => h.X), maxX = cutHoles.Max(h => h.X);
        double minY = cutHoles.Min(h => h.Y), maxY = cutHoles.Max(h => h.Y);
        double spanX = Math.Max(0.3, maxX - minX), spanY = Math.Max(0.3, maxY - minY);

        const int insetSize = 148;
        const int pad = 16;
        Rectangle box = new(usable.Left + 8, usable.Bottom - insetSize - pad - 14, insetSize, insetSize + 14);
        if (box.Bottom > usable.Bottom || box.Right > usable.Right) return;

        using Brush bg = new SolidBrush(Color.FromArgb(252, 252, 246));
        using Pen frame = new(Color.FromArgb(90, 70, 40), 1.3f);
        graphics.FillRectangle(bg, box);
        graphics.DrawRectangle(frame, box);

        using Font titleFont = new("Segoe UI", 6.5f, FontStyle.Bold);
        TextRenderer.DrawText(graphics, "DETAIL A - CUT (ENLARGED)", titleFont,
            new Rectangle(box.X + 3, box.Y + 2, box.Width - 6, 12), Color.FromArgb(70, 50, 20), TextFormatFlags.Left);

        Rectangle plot = new(box.X + 12, box.Y + 16, box.Width - 24, box.Height - 30);
        double scale = Math.Min(plot.Width / spanX, plot.Height / spanY) * 0.82;
        double cx = (minX + maxX) / 2.0, cy = (minY + maxY) / 2.0;
        PointF Local(double wx, double wy) => new(
            (float)(plot.X + plot.Width / 2.0 + (wx - cx) * scale),
            (float)(plot.Y + plot.Height / 2.0 - (wy - cy) * scale));

        using Pen burdenPen = new(Color.FromArgb(150, 100, 40), 1.0f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
        using Font dimFont = new("Segoe UI", 6f);
        BlastHole? cutAnchor = cutHoles.FirstOrDefault(h => h.Group == HoleGroupType.Cut);
        BlastHole? reliefAnchor = cutHoles.Where(h => h.Group == HoleGroupType.Empty)
            .OrderBy(h => cutAnchor is null ? 0 : Math.Sqrt(Math.Pow(h.X - cutAnchor.X, 2) + Math.Pow(h.Y - cutAnchor.Y, 2)))
            .FirstOrDefault();
        if (cutAnchor is not null && reliefAnchor is not null)
        {
            PointF p1 = Local(cutAnchor.X, cutAnchor.Y);
            PointF p2 = Local(reliefAnchor.X, reliefAnchor.Y);
            graphics.DrawLine(burdenPen, p1, p2);
            double burdenMm = Math.Sqrt(Math.Pow(reliefAnchor.X - cutAnchor.X, 2) + Math.Pow(reliefAnchor.Y - cutAnchor.Y, 2)) * 1000.0;
            PointF mid = new((p1.X + p2.X) / 2f, (p1.Y + p2.Y) / 2f);
            TextRenderer.DrawText(graphics, $"B={burdenMm:F0}mm", dimFont, new Point((int)mid.X + 3, (int)mid.Y - 12), Color.FromArgb(110, 75, 30));
        }

        foreach (BlastHole h in cutHoles)
        {
            PointF p = Local(h.X, h.Y);
            Color c = GroupColor(h.Group);
            using Brush hb = new SolidBrush(h.Group == HoleGroupType.Empty ? Color.White : c);
            using Pen hp = new(c, 1.2f);
            graphics.FillEllipse(hb, p.X - 4, p.Y - 4, 8, 8);
            graphics.DrawEllipse(hp, p.X - 4, p.Y - 4, 8, 8);
        }
    }

    private static IEnumerable<List<BlastHole>> CutStageGroups(IEnumerable<BlastHole> holes) =>
        holes.Where(h => h.Group == HoleGroupType.Cut)
            .GroupBy(CutStageKey)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => SortByAngle(g.ToList()));

    private static string CutStageKey(BlastHole hole)
    {
        string remarks = hole.Remarks;
        if (remarks.Contains("first square", StringComparison.OrdinalIgnoreCase)) return "01-first";
        if (remarks.Contains("second square", StringComparison.OrdinalIgnoreCase)) return "02-second";
        if (remarks.Contains("third square", StringComparison.OrdinalIgnoreCase)) return "03-third";
        if (remarks.Contains("fourth square", StringComparison.OrdinalIgnoreCase)) return "04-fourth";
        if (remarks.Contains("wedge", StringComparison.OrdinalIgnoreCase)) return "01-wedge-" + hole.DelayNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return "99-cut-" + hole.DelayNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static IEnumerable<List<BlastHole>> RowGroups(IEnumerable<BlastHole> holes, double tolerance)
    {
        double tol = Math.Max(0.05, tolerance);
        return holes
            .GroupBy(h => (int)Math.Round(h.Y / tol))
            .OrderBy(g => g.Average(h => h.Y))
            .Select(g => g.OrderBy(h => h.X).ToList())
            .Where(g => g.Count >= 2);
    }

    private static IEnumerable<List<BlastHole>> PerimeterRuns(IEnumerable<BlastHole> holes)
    {
        List<BlastHole> list = holes.ToList();
        if (list.Count < 2) yield break;

        foreach (IGrouping<string, BlastHole> group in list.GroupBy(PerimeterKey).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            List<BlastHole> sorted = SortByAngle(group.ToList());
            if (sorted.Count >= 2) yield return sorted;
        }
    }

    private static string PerimeterKey(BlastHole hole)
    {
        string remarks = hole.Remarks;
        if (remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase)) return "second-contour";
        if (remarks.Contains("crown", StringComparison.OrdinalIgnoreCase)) return "contour-crown";
        if (remarks.Contains("wall", StringComparison.OrdinalIgnoreCase)) return "contour-wall";
        return hole.Group.ToString();
    }

    private static List<BlastHole> SortByAngle(List<BlastHole> holes)
    {
        if (holes.Count <= 2) return holes.OrderBy(h => h.X).ThenBy(h => h.Y).ToList();
        double cx = holes.Average(h => h.X);
        double cy = holes.Average(h => h.Y);
        return holes.OrderBy(h => Math.Atan2(h.Y - cy, h.X - cx)).ToList();
    }

    private static void DrawSplitRow(Graphics graphics, Pen pen, IReadOnlyList<BlastHole> row, Func<double, double, PointF> map)
    {
        if (row.Count < 2) return;
        double[] gaps = row.Zip(row.Skip(1), (a, b) => Math.Abs(b.X - a.X)).Where(g => g > 1e-6).OrderBy(g => g).ToArray();
        double median = gaps.Length == 0 ? 0.0 : gaps[gaps.Length / 2];
        double maxGap = Math.Max(1.6, median * 1.65);
        for (int i = 0; i < row.Count - 1; i++)
        {
            if (Math.Abs(row[i + 1].X - row[i].X) > maxGap) continue;
            graphics.DrawLine(pen, map(row[i].X, row[i].Y), map(row[i + 1].X, row[i + 1].Y));
        }
    }

    private static void DrawConnectedRun(Graphics graphics, Pen pen, IReadOnlyList<BlastHole> holes, Func<double, double, PointF> map, bool close)
    {
        if (holes.Count < 2) return;
        for (int i = 0; i < holes.Count - 1; i++)
        {
            graphics.DrawLine(pen, map(holes[i].X, holes[i].Y), map(holes[i + 1].X, holes[i + 1].Y));
        }
        if (close && holes.Count > 2)
        {
            graphics.DrawLine(pen, map(holes[^1].X, holes[^1].Y), map(holes[0].X, holes[0].Y));
        }
    }

    private static void DrawHoleBottom(Graphics graphics, Func<double, double, PointF> map, BlastHole hole, PointF collar)
    {
        if (hole.IsEmpty) return;
        if (Math.Abs(hole.BottomX - hole.X) < 0.001 && Math.Abs(hole.BottomY - hole.Y) < 0.001) return;

        PointF bottom = map(hole.BottomX, hole.BottomY);
        using Pen toePen = new(Color.FromArgb(115, 70, 70, 70), 1) { DashStyle = DashStyle.Dot };
        graphics.DrawLine(toePen, collar, bottom);
        graphics.DrawEllipse(toePen, bottom.X - 3, bottom.Y - 3, 6, 6);
        graphics.DrawLine(toePen, bottom.X - 4, bottom.Y, bottom.X + 4, bottom.Y);
        graphics.DrawLine(toePen, bottom.X, bottom.Y - 4, bottom.X, bottom.Y + 4);
    }

    /// <summary>Hole-group colours come from the shared RoundCadPalette, so the face view, the calculation note and the
    /// drawings use the same colour per group. Relief holes keep their own blue, which reads on both canvas themes.</summary>
    internal static Color GroupColor(HoleGroupType group) => group == HoleGroupType.Empty
        ? Color.FromArgb(0, 132, 180)
        : ColorTranslator.FromHtml(RoundCadPalette.ForGroup(group));

    private Color HoleColor(BlastHole hole, double maxCharge)
    {
        if (_viewMode == CanvasViewMode.Pattern && !HasDisplayOption(CanvasDisplayOptions.ChargeColour))
            return GroupColor(hole.Group);
        if (_viewMode == CanvasViewMode.Delay)
        {
            if (HasDisplayOption(CanvasDisplayOptions.DelayMonochrome))
                return Color.FromArgb(40, 40, 40);
            if (hole.IsEmpty) return Color.FromArgb(0, 132, 180);
            if (!SheetFurnitureEnabled && _design is not null)
            {
                double t = CanvasDisplayMath.DelayFraction(_design.Pattern.Holes.Where(x => !x.IsEmpty).Select(x => x.DelayNumber), hole.DelayNumber);
                (byte rr, byte gg, byte bb) = CanvasDisplayMath.DelayRamp(t);
                return Color.FromArgb(rr, gg, bb);
            }
            Color[] palette =
            [
                Color.FromArgb(197, 48, 48),
                Color.FromArgb(220, 126, 35),
                Color.FromArgb(214, 177, 38),
                Color.FromArgb(64, 150, 75),
                Color.FromArgb(42, 125, 180),
                Color.FromArgb(82, 89, 177),
                Color.FromArgb(147, 78, 160),
                Color.FromArgb(110, 110, 110)
            ];
            int index = Math.Abs(hole.DelayNumber) % palette.Length;
            return palette[index];
        }

        if (hole.IsEmpty || hole.ChargeKg <= 0) return Color.FromArgb(0, 132, 180);
        double ratio = Math.Clamp(hole.ChargeKg / maxCharge, 0, 1);
        int red = 150 + (int)(90 * ratio);
        int green = 180 - (int)(120 * ratio);
        return Color.FromArgb(red, green, 45);
    }

    private sealed record DraftEntity(CanvasDraftTool Tool, List<PointF> Points);
}
