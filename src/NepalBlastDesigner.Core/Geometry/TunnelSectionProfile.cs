namespace NepalBlastDesigner.Core.Geometry;

public enum TunnelSectionShape
{
    Circular,
    DSection,
    InvertedD,
    CircularHorseshoe,
    Horseshoe,
    CurvedHorseshoe,
    ModifiedHorseshoe,
    CustomPolyline
}

public enum ProfileSegmentType
{
    Line,
    Arc,
    SplineApproximation
}

public sealed record ProfilePoint(double X, double Y, string Tag = "");

public sealed record ProfileSegment(
    ProfileSegmentType Type,
    ProfilePoint Start,
    ProfilePoint End,
    ProfilePoint? Center = null,
    double Radius = 0,
    double StartAngleDeg = 0,
    double EndAngleDeg = 0,
    bool Clockwise = false);

public sealed class TunnelSectionProfile
{
    public string TemplateId { get; init; } = "";
    public TunnelSectionShape Shape { get; init; }
    public GeometryType GeometryType { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }
    public double Area { get; init; }
    public double Perimeter { get; init; }
    public double HydraulicRadius => Perimeter <= 0 ? 0 : Area / Perimeter;
    public List<ProfileSegment> Segments { get; init; } = [];
    public List<ProfilePoint> SampledBoundary { get; init; } = [];
    public Dictionary<string, double> Parameters { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string Notes { get; init; } = "";
}
