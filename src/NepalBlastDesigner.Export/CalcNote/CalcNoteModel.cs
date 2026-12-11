namespace NepalBlastDesigner.Export.CalcNote;

// Mathcad-style calculation note: a document model built from a BlastDesign by CalcNoteBuilder and drawn to PDF by
// CalcNotePdfRenderer. The model holds no layout; the renderer holds no engineering.
//
// MATH MARKUP (Symbol, Expression, Substituted strings) - a small TeX subset, parsed by MathLayout:
//   a_b  a_{bc}  x^2  x^{n+1}   sub/superscripts (a lone letter is italic; a run of 2+ letters is upright: max, ceil, LP)
//   \frac{num}{den}   \sqrt{x}   \left( \right) not needed: ( ) [ ] are drawn as-is and scale with a fraction inside
//   \rho \phi \alpha \beta \pi \Delta \sigma \mu \lambda \theta \Sigma   Greek (Symbol font)
//   \cdot  \times  \le  \ge  \approx  \pm  \to   operators
//   \text{words}   upright text inside an expression (units, words)
//   Numbers are upright. Spaces are ignored except inside \text{}.

/// <summary>Whole note.</summary>
public sealed record CalcNoteDocument(
    string Title,
    string Subtitle,
    IReadOnlyList<CalcKeyValue> TitleBlock,      // project / tunnel / chainage / drawing / prepared-checked-approved / status
    IReadOnlyList<CalcSection> Sections,
    IReadOnlyList<string> FooterLines,           // OutputStamp.Lines(design): status, version, library version, disclaimer - on EVERY page
    string Watermark);                           // OutputStamp.Watermark(design): "" | "DRAFT" | "NOT READY"

public sealed record CalcKeyValue(string Key, string Value);

/// <summary>Numbered section ("3 Cut design"). Blocks flow top to bottom; the renderer may break pages between blocks
/// and inside tables (repeating the header row), never inside a step, an input row or a chart.</summary>
public sealed record CalcSection(string Number, string Title, IReadOnlyList<CalcBlock> Blocks, bool StartOnNewPage = false);

/// <summary>Every block may carry a stable Id (e.g. "ntnu.cut.relief.area"), used by the editable Calc Sheet tab to hide
/// or override a block and by traceability links. Empty = no id (cannot be edited individually).</summary>
public abstract record CalcBlock
{
    public string Id { get; init; } = "";
}

/// <summary>Plain paragraph. Italic = note style (muted).</summary>
public sealed record CalcParagraph(string Text, bool Italic = false) : CalcBlock;

/// <summary>Sub-heading inside a section ("3.2 Relief holes").</summary>
public sealed record CalcSubheading(string Number, string Title) : CalcBlock;

/// <summary>Mathcad "definition" rows: Symbol := Value Unit, with the description on the left and the source on the right.</summary>
public sealed record CalcInputGroup(string Caption, IReadOnlyList<CalcInput> Inputs) : CalcBlock;

/// <param name="Symbol">math markup, e.g. "d_{h}"</param>
/// <param name="ValueText">already formatted (InvariantCulture), e.g. "45" or "Medium" for a non-numeric input</param>
/// <param name="Unit">math markup or plain, e.g. "mm", "kg/m^3", "" for none</param>
/// <param name="Source">short citation, e.g. "Input", "NTNU 2A-05 Table 3.2", "Nepal practice (DoED Table 6-7), reference only"</param>
public sealed record CalcInput(string Description, string Symbol, string ValueText, string Unit, string Source);

/// <summary>One worked calculation, drawn Mathcad-style:
///   Title                                                     [Source]
///   Symbol = Expression
///          = Substituted
///          = Result Unit                                      [check badge]
///   note (muted, optional)</summary>
/// <param name="Expression">symbolic form, math markup; "" when the value is read from a table/chart (then Substituted holds the reading)</param>
/// <param name="Substituted">numbers put in, math markup; "" to skip that line</param>
/// <param name="ResultText">formatted result, e.g. "0.87"</param>
public sealed record CalcStep(
    string Title,
    string Symbol,
    string Expression,
    string Substituted,
    string ResultText,
    string Unit,
    string Source,
    string Note = "",
    CalcCheck? Check = null,
    IReadOnlyList<string>? Uses = null) : CalcBlock;   // symbols of inputs/earlier results this step uses (traceability);
                                                      // the renderer numbers every step as an equation "(4.3)" and can
                                                      // print "uses (2.1), (4.2)" by resolving these symbols to the
                                                      // equation/input that defined them

/// <summary>Pass/fail/info badge next to a result, e.g. ("PPV <= 50 mm/s", CheckState.Pass).</summary>
public sealed record CalcCheck(string Text, CheckState State);
public enum CheckState { Pass, Warn, Fail, Info }

/// <summary>Table. Columns listed in NumericColumns are right-aligned. TotalRow = last row is a bold total.
/// ColumnWeights: relative widths (null = share by content). RowColors: optional per-row swatch hex (left of first column), e.g. hole group.</summary>
public sealed record CalcTable(
    string Caption,
    IReadOnlyList<string> Header,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    IReadOnlyList<int> NumericColumns,
    IReadOnlyList<double>? ColumnWeights = null,
    bool TotalRow = false,
    IReadOnlyList<string?>? RowColors = null,
    double FontSize = 8) : CalcBlock;

/// <summary>Summary tiles across the page (KPI strip): label, value, unit, state.</summary>
public sealed record CalcSummaryTiles(IReadOnlyList<CalcTile> Tiles) : CalcBlock;
public sealed record CalcTile(string Label, string ValueText, string Unit, CheckState State = CheckState.Info);

/// <summary>Two or more blocks side by side (charts only), equal widths.</summary>
public sealed record CalcRow(IReadOnlyList<CalcBlock> Items) : CalcBlock;

/// <summary>X-Y or category chart drawn as vectors in the palette.</summary>
/// <param name="Categories">non-null = category axis (bar charts); point X = category index 0..n-1</param>
public sealed record CalcChart(
    string Caption,
    string XLabel,
    string YLabel,
    IReadOnlyList<ChartSeries> Series,
    IReadOnlyList<string>? Categories = null,
    bool LogX = false,
    bool LogY = false,
    IReadOnlyList<ChartRefLine>? RefLines = null,
    IReadOnlyList<ChartMarker>? Markers = null,
    double HeightMm = 62,
    bool HorizontalBars = false,
    string Source = "",
    double? XMin = null, double? XMax = null,   // fixed axis ranges (e.g. the book figure's ranges); null = auto
    double? YMin = null, double? YMax = null) : CalcBlock;

/// <summary>Chart look, after ggplot2: Grey = theme_grey (default), Bw = theme_bw, Classic = theme_classic.</summary>
public enum CalcChartTheme { Grey, Bw, Classic }

public enum SeriesStyle { Line, StepLine, Markers, LineMarkers, Bars }

/// <param name="PointColors">Bars only: optional colour per point (e.g. hole group of that delay); null = series colour</param>
public sealed record ChartSeries(
    string Name,
    string ColorHex,
    IReadOnlyList<ChartPoint> Points,
    SeriesStyle Style,
    bool Dashed = false,
    IReadOnlyList<string>? PointColors = null);

public readonly record struct ChartPoint(double X, double Y);

/// <summary>Horizontal (value on Y) or vertical (value on X) reference line with a label, e.g. PPV limit.</summary>
public sealed record ChartRefLine(bool Horizontal, double Value, string Label, string ColorHex, bool Dashed = true);

/// <summary>Labelled point, e.g. the design distance on the PPV curve.</summary>
public sealed record ChartMarker(double X, double Y, string Label, string ColorHex);

/// <summary>Face view: tunnel profile and holes coloured by group, equal axis scale, metres.</summary>
public sealed record CalcFacePlot(
    string Caption,
    IReadOnlyList<ChartPoint> Profile,               // closed polyline
    IReadOnlyList<FaceHole> Holes,
    IReadOnlyList<(string Label, string ColorHex)> Legend,
    double HeightMm = 95) : CalcBlock;

public sealed record FaceHole(double X, double Y, double DiameterMm, string ColorHex, bool Empty, string Label);

/// <summary>Dimensioned engineering drawing (tunnel profile, cut detail, V-cut plan). Coordinates in metres, equal scale,
/// Y up. Drawn black on white with thin lines; dimension lines with arrowheads/ticks and centred text like a CAD drawing.</summary>
public sealed record CalcDrawing(
    string Caption,
    IReadOnlyList<DrawItem> Items,
    double HeightMm = 90,
    string Source = "",
    string ScaleNote = "") : CalcBlock;

public abstract record DrawItem;
/// <summary>Polyline; Closed joins last to first. Weight: 0 thin (0.35 pt), 1 medium (0.6 pt), 2 heavy (0.9 pt). Style: Solid, Dashed, Center (long-short).</summary>
public sealed record DrawPolyline(IReadOnlyList<ChartPoint> Points, bool Closed = false, int Weight = 1, LineStyle Style = LineStyle.Solid, string? ColorHex = null) : DrawItem;
public enum LineStyle { Solid, Dashed, Center, Dotted }
/// <summary>Circle of real diameter (m); Filled = charged hole, open = relief/empty. Label drawn beside it (small).</summary>
public sealed record DrawCircle(double X, double Y, double DiameterM, bool Filled, string Label = "", string? ColorHex = null, double MinDisplayMm = 1.2) : DrawItem;
/// <summary>Aligned dimension between two points, offset perpendicular by OffsetM (sign = side); Text e.g. "a = 0.179 m" or "6.20".</summary>
public sealed record DrawDimension(ChartPoint From, ChartPoint To, double OffsetM, string Text) : DrawItem;
/// <summary>Angle dimension: arc at Vertex between the rays to P1 and P2, radius RadiusM, with Text (e.g. "60°").</summary>
public sealed record DrawAngle(ChartPoint Vertex, ChartPoint P1, ChartPoint P2, double RadiusM, string Text) : DrawItem;
/// <summary>Free text at a point (Avoid: a label of the point, placed clear of other text, holes and lines, above it by preference); Anchor: 0 left, 1 centre, 2 right. Leader: optional point the text points to with a thin line.</summary>
public sealed record DrawText(double X, double Y, string Text, int Anchor = 0, double SizePt = 7, ChartPoint? Leader = null, bool Avoid = false) : DrawItem;
/// <summary>Radius dimension from Centre to a point on the arc at AngleDeg, text e.g. "R 3.10".</summary>
public sealed record DrawRadius(ChartPoint Centre, double RadiusM, double AngleDeg, string Text) : DrawItem;

/// <summary>Traceability map: for each key output, which inputs and equations feed it (rendered as a compact table
/// "Output | Value | Depends on (inputs) | Equations").</summary>
public sealed record CalcTraceMap(string Caption, IReadOnlyList<TraceRow> Rows) : CalcBlock;
public sealed record TraceRow(string Output, string Symbol, string ValueText, string Unit, IReadOnlyList<string> InputSymbols, IReadOnlyList<string> StepSymbols);
