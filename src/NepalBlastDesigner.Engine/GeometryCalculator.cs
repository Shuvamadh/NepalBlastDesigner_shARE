using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Engine;

public sealed record GeometryResult(GeometryType GeometryType, double Width, double Height, double Radius, double Springline, double Area, double Perimeter, bool IsShaft);

public static class GeometryCalculator
{
    public static GeometryResult Compute(DesignInput input)
    {
        var profile = TunnelSectionCatalog.Build(input);
        double radius = profile.Parameters.GetValueOrDefault("Radius", profile.Parameters.GetValueOrDefault("CrownRadius", profile.Width / 2.0));
        double springline = profile.Parameters.GetValueOrDefault("SpringlineY", profile.Parameters.GetValueOrDefault("InvertCornerY", 0));
        bool isShaft = profile.GeometryType is GeometryType.CircularShaft or GeometryType.RectangularShaft;
        return new GeometryResult(profile.GeometryType, profile.Width, profile.Height, radius, springline, profile.Area, profile.Perimeter, isShaft);
    }
}
