using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;

namespace NepalBlastDesigner.Engine.Geometry;

public static class TunnelSectionCatalog
{
    public const double GeometryTolerance = 1e-9;
    public const double FlatInvertTolerance = 1e-5;
    public const double ModifiedHorseshoeAreaCoefficient = 3.253572;
    public const double ModifiedHorseshoePerimeterCoefficient = 6.426334;
    public const double ModifiedHorseshoeHydraulicRadiusCoefficient = 0.506287;
    public const double ModifiedHorseshoeACoefficient = 0.780776;
    public const double ModifiedHorseshoeBCoefficient = 1.561553;

    public static GeometryType[] BasicGeometryTypes { get; } =
    [
        GeometryType.DShapeTunnel,
        GeometryType.CircularTunnel,
        GeometryType.CircularHorseshoeTunnel,
        GeometryType.HorseshoeTunnel,
        GeometryType.CurvedHorseshoeTunnel
    ];

    public static string DisplayName(GeometryType type) => type switch
    {
        GeometryType.DShapeTunnel => "Inverted D",
        GeometryType.CircularTunnel or GeometryType.CircularShaft => "Circular",
        GeometryType.CircularHorseshoeTunnel => "Circular Horseshoe",
        GeometryType.HorseshoeTunnel => "Horseshoe",
        GeometryType.CurvedHorseshoeTunnel => "Curved Horseshoe",
        GeometryType.DSectionTunnel => "Legacy D Section",
        GeometryType.ModifiedHorseshoeTunnel => "Legacy Modified Horseshoe",
        GeometryType.RectangularTunnel or GeometryType.RectangularShaft => "Legacy Rectangular",
        GeometryType.CustomPolyline => "Custom Polyline",
        _ => type.ToString()
    };

    public static bool IsProductionShape(GeometryType type) => BasicGeometryTypes.Contains(type);

    public static TunnelSectionProfile Build(DesignInput input)
    {
        double width = Math.Max(0.5, input.Width);
        double height = Math.Max(0.5, input.Height);
        return input.GeometryType switch
        {
            GeometryType.CircularTunnel or GeometryType.CircularShaft => CreateCircular(input.ArchRadius > 0 ? input.ArchRadius : Math.Min(width, height) / 2.0, input.GeometryType),
            GeometryType.DShapeTunnel => CreateInvertedD(width, height, input.ArchRadius > 0 ? input.ArchRadius : Math.Max(width / 2.0, height / 2.0)),
            GeometryType.CircularHorseshoeTunnel => CreateCircularHorseshoe(
                input.ArchRadius > 0 ? input.ArchRadius : Math.Max(width / 2.0, height / 2.0),
                height,
                input.InvertDish,
                input.FlatInvert),
            GeometryType.HorseshoeTunnel => CreateHorseshoe(
                input.ArchRadius > 0 ? input.ArchRadius : width / 2.0,
                height,
                width,
                input.InvertDish,
                input.FlatInvert),
            GeometryType.CurvedHorseshoeTunnel => CreateCurvedHorseshoe(
                input.ArchRadius > 0 ? input.ArchRadius : width / 2.0,
                height,
                input.SidewallRadius > 0 ? input.SidewallRadius : Math.Max(width, height) * 2.0,
                width,
                input.InvertDish,
                input.FlatInvert),
            GeometryType.DSectionTunnel => CreateLegacyDSection(width, height),
            GeometryType.ModifiedHorseshoeTunnel => CreateModifiedHorseshoe(input.ArchRadius > 0 ? input.ArchRadius : width / ModifiedHorseshoeBCoefficient),
            GeometryType.RectangularTunnel or GeometryType.RectangularShaft => CreateRectangular(width, height, input.GeometryType),
            _ => CreateHorseshoe(Math.Max(width / 2.0, height / 2.0), height, width, input.InvertDish, input.FlatInvert)
        };
    }

    public static TunnelSectionProfile CreateCircular(double radius, GeometryType geometryType = GeometryType.CircularTunnel)
    {
        radius = Math.Max(0.25, radius);
        List<ProfilePoint> points = [];
        for (int i = 0; i < 96; i++)
        {
            double theta = 2.0 * Math.PI * i / 96.0;
            points.Add(new ProfilePoint(radius * Math.Cos(theta), radius * Math.Sin(theta), "crown_side_arc"));
        }
        points = ClosePolygon(points);
        Dictionary<string, double> parameters = BoundsParameters(points);
        parameters["Radius"] = radius;
        return BuildProfile("RS2_CIRCULAR", TunnelSectionShape.Circular, geometryType, points, parameters, "Circular section generated around the insertion point (0,0).");
    }

    public static TunnelSectionProfile CreateInvertedD(double width, double height, double radius)
    {
        width = Math.Max(0.5, width);
        height = Math.Max(0.5, height);
        double halfWidth = width / 2.0;
        radius = Math.Max(radius, halfWidth);

        double topY = height / 2.0;
        double bottomY = -height / 2.0;
        ProfilePoint center = new(0, topY - radius);
        double verticalOffset = Math.Sqrt(Math.Max(0, radius * radius - halfWidth * halfWidth));
        double springlineY = center.Y + verticalOffset;
        double startAngle = Math.Atan2(verticalOffset, halfWidth);
        double endAngle = Math.PI - startAngle;

        List<ProfilePoint> points = ArcPoints(center, radius, startAngle, endAngle, 40, true, "crown");
        double sideHeight = springlineY - bottomY;
        double[] leftWallFactors = [0.02, 0.04, 0.06, 0.08, 0.10, 0.20, 0.30, 0.40, 0.50, 0.60, 0.70, 0.80, 0.90, 1.00];
        foreach (double f in leftWallFactors)
        {
            points.Add(new ProfilePoint(-halfWidth, springlineY - f * sideHeight, f >= 1.0 ? "corner" : "left_wall"));
        }
        for (int i = 1; i <= 20; i++)
        {
            points.Add(new ProfilePoint(-halfWidth + i * (width / 20.0), bottomY, i == 20 ? "corner" : "bottom"));
        }
        double[] rightWallFactors = [0.90, 0.80, 0.70, 0.60, 0.50, 0.40, 0.30, 0.20, 0.10, 0.08, 0.06, 0.04, 0.02, 0.00];
        foreach (double f in rightWallFactors)
        {
            points.Add(new ProfilePoint(halfWidth, springlineY - f * sideHeight, f <= 0.0 ? "corner" : "right_wall"));
        }

        points = ClosePolygon(points);
        Dictionary<string, double> parameters = BoundsParameters(points);
        parameters["Radius"] = radius;
        parameters["SpringlineY"] = springlineY;
        parameters["TopY"] = topY;
        parameters["BottomY"] = bottomY;
        return BuildProfile("RS2_INVERTED_D", TunnelSectionShape.InvertedD, GeometryType.DShapeTunnel, points, parameters, "Inverted D section with crown radius, vertical sidewalls and a flat bottom.");
    }

    public static TunnelSectionProfile CreateCircularHorseshoe(double radius, double heightToCorners, double invertDish, bool flatInvert = false)
    {
        radius = Math.Max(0.25, radius);
        heightToCorners = Math.Max(0.5, heightToCorners);
        double dish = flatInvert ? 0 : Math.Max(0, invertDish);
        double topY = (heightToCorners + dish) / 2.0;
        double invertCornerY = topY - heightToCorners;
        ProfilePoint center = new(0, topY - radius);
        double yRelative = invertCornerY - center.Y;
        if (Math.Abs(yRelative) > radius)
        {
            throw new ArgumentException("Invalid Circular Horseshoe: Radius is too small for the selected Height to Corners and Invert Dish.");
        }
        double halfChord = Math.Sqrt(Math.Max(0, radius * radius - yRelative * yRelative));
        double startAngle = Math.Atan2(yRelative, halfChord);
        double endAngle = Math.PI - startAngle;

        List<ProfilePoint> points = ArcPoints(center, radius, startAngle, endAngle, 40, true, "crown_side_arc");
        points.AddRange(InvertPoints(halfChord, invertCornerY, dish, 20));
        points = ClosePolygon(points);

        Dictionary<string, double> parameters = BoundsParameters(points);
        parameters["Radius"] = radius;
        parameters["HeightToCorners"] = heightToCorners;
        parameters["InvertDish"] = dish;
        parameters["InvertCornerY"] = invertCornerY;
        return BuildProfile("RS2_CIRCULAR_HORSESHOE", TunnelSectionShape.CircularHorseshoe, GeometryType.CircularHorseshoeTunnel, points, parameters, "Circular Horseshoe generated from insertion-point geometry.");
    }

    public static TunnelSectionProfile CreateHorseshoe(double radius, double overallHeightToCorners, double invertWidth, double invertDish, bool flatInvert = false)
    {
        radius = Math.Max(0.25, radius);
        overallHeightToCorners = Math.Max(0.5, overallHeightToCorners);
        invertWidth = Math.Max(0.5, invertWidth);
        double dish = flatInvert ? 0 : Math.Max(0, invertDish);
        double topY = (overallHeightToCorners + dish) / 2.0;
        double invertCornerY = topY - overallHeightToCorners;
        ProfilePoint center = new(0, topY - radius);
        double halfWidth = invertWidth / 2.0;
        ProfilePoint rightCorner = new(halfWidth, invertCornerY);
        ProfilePoint leftCorner = new(-halfWidth, invertCornerY);
        double vx = rightCorner.X - center.X;
        double vy = rightCorner.Y - center.Y;
        double dist = Math.Sqrt(vx * vx + vy * vy);
        if (dist < radius)
        {
            throw new ArgumentException("Invalid Horseshoe: tangent wall cannot be created. Increase height/width or reduce radius.");
        }
        double alpha = Math.Atan2(vy, vx);
        double beta = Math.Acos(Math.Clamp(radius / Math.Max(radius, dist), -1.0, 1.0));
        double thetaRight = alpha + beta;
        double thetaLeft = Math.PI - thetaRight;
        ProfilePoint rightTangent = new(center.X + radius * Math.Cos(thetaRight), center.Y + radius * Math.Sin(thetaRight), "right_tangent_wall");
        ProfilePoint leftTangent = new(-rightTangent.X, rightTangent.Y, "left_tangent_wall");

        List<ProfilePoint> points = ArcPoints(center, radius, thetaRight, thetaLeft, 40, true, "crown_side_arc");
        points.AddRange(LinePoints(leftTangent, leftCorner with { Tag = "corner" }, 10, false, "left_tangent_wall"));
        points.AddRange(InvertPoints(halfWidth, invertCornerY, dish, 20));
        points.AddRange(LinePoints(rightCorner, rightTangent, 10, false, "right_tangent_wall"));
        points = ClosePolygon(points);

        Dictionary<string, double> parameters = BoundsParameters(points);
        parameters["Radius"] = radius;
        parameters["InvertWidth"] = invertWidth;
        parameters["InvertDish"] = dish;
        parameters["InvertCornerY"] = invertCornerY;
        return BuildProfile("RS2_HORSESHOE", TunnelSectionShape.Horseshoe, GeometryType.HorseshoeTunnel, points, parameters, "Horseshoe generated from tangent-wall geometry.");
    }

    public static TunnelSectionProfile CreateCurvedHorseshoe(double crownRadius, double overallHeightToInvertCorners, double sidewallRadius, double invertWidth, double invertDish, bool flatInvert = false)
    {
        crownRadius = Math.Max(0.25, crownRadius);
        overallHeightToInvertCorners = Math.Max(0.5, overallHeightToInvertCorners);
        if (sidewallRadius <= crownRadius)
        {
            throw new ArgumentException("Invalid Curved Horseshoe: Sidewall Radius must be greater than Crown Radius.");
        }
        invertWidth = Math.Max(0.5, invertWidth);
        double dish = flatInvert ? 0 : Math.Max(0, invertDish);
        double topY = (overallHeightToInvertCorners + dish) / 2.0;
        double invertCornerY = topY - overallHeightToInvertCorners;
        ProfilePoint crownCenter = new(0, topY - crownRadius);
        double halfWidth = invertWidth / 2.0;
        ProfilePoint rightCorner = new(halfWidth, invertCornerY);
        ProfilePoint leftCorner = new(-halfWidth, invertCornerY);
        double vx = rightCorner.X - crownCenter.X;
        double vy = rightCorner.Y - crownCenter.Y;
        double vLen = Math.Sqrt(vx * vx + vy * vy);
        double k = sidewallRadius - crownRadius;
        if (vLen <= GeometryTolerance)
        {
            vLen = GeometryTolerance;
        }
        double m = (sidewallRadius * sidewallRadius - vLen * vLen - k * k) / (2.0 * k);
        double rawRatio = m / vLen;
        if (rawRatio < -1.0 - 1e-9 || rawRatio > 1.0 + 1e-9)
        {
            throw new ArgumentException("Invalid Curved Horseshoe: no valid tangent solution for the supplied parameters.");
        }

        double ratio = Math.Clamp(rawRatio, -1.0, 1.0);
        double phi = Math.Atan2(vy, vx);
        double delta = Math.Acos(ratio);
        double a = phi + delta;
        double b = phi - delta;
        double thetaRight = Math.Cos(a) >= Math.Cos(b) ? a : b;
        double ux = Math.Cos(thetaRight);
        double uy = Math.Sin(thetaRight);
        ProfilePoint rightTangent = new(crownCenter.X + crownRadius * ux, crownCenter.Y + crownRadius * uy, "right_sidewall");
        ProfilePoint leftTangent = new(-rightTangent.X, rightTangent.Y, "left_sidewall");
        double thetaLeft = Math.PI - thetaRight;
        ProfilePoint rightSideCenter = new(crownCenter.X - k * ux, crownCenter.Y - k * uy);
        ProfilePoint leftSideCenter = new(-rightSideCenter.X, rightSideCenter.Y);

        List<ProfilePoint> points = ArcPoints(crownCenter, crownRadius, thetaRight, thetaLeft, 40, true, "crown");
        double start = Angle(leftSideCenter, leftTangent);
        double end = EnsureCcwEnd(start, Angle(leftSideCenter, leftCorner));
        points.AddRange(ArcPoints(leftSideCenter, sidewallRadius, start, end, 10, false, "left_sidewall"));
        points.AddRange(InvertPoints(halfWidth, invertCornerY, dish, 20));
        start = Angle(rightSideCenter, rightCorner);
        end = EnsureCcwEnd(start, Angle(rightSideCenter, rightTangent));
        points.AddRange(ArcPoints(rightSideCenter, sidewallRadius, start, end, 10, false, "right_sidewall"));
        points = ClosePolygon(points);

        Dictionary<string, double> parameters = BoundsParameters(points);
        parameters["CrownRadius"] = crownRadius;
        parameters["Radius"] = crownRadius;
        parameters["SidewallRadius"] = sidewallRadius;
        parameters["InvertWidth"] = invertWidth;
        parameters["InvertDish"] = dish;
        parameters["InvertCornerY"] = invertCornerY;
        return BuildProfile("RS2_CURVED_HORSESHOE", TunnelSectionShape.CurvedHorseshoe, GeometryType.CurvedHorseshoeTunnel, points, parameters, "Curved Horseshoe generated from crown/sidewall tangent geometry.");
    }

    public static TunnelSectionProfile CreateLegacyDSection(double width, double height)
    {
        width = Math.Max(0.5, width);
        height = Math.Max(0.5, height);
        double radius = width / 2.0;
        double springline = Math.Max(-height / 2.0 + 0.1, height / 2.0 - radius);
        double bottomY = -height / 2.0;
        List<ProfilePoint> points =
        [
            new(-radius, bottomY, "bottom"),
            new(radius, bottomY, "bottom"),
            new(radius, springline, "right_wall")
        ];
        points.AddRange(ArcPoints(new ProfilePoint(0, springline), radius, 0, Math.PI, 64, false, "crown"));
        points.Add(new ProfilePoint(-radius, bottomY, "left_wall"));
        points = ClosePolygon(points);
        Dictionary<string, double> parameters = BoundsParameters(points);
        parameters["Radius"] = radius;
        parameters["SpringlineY"] = springline;
        return BuildProfile("LEGACY_D_SECTION", TunnelSectionShape.DSection, GeometryType.DSectionTunnel, points, parameters, "Legacy D section kept only for backward-compatible project loading.");
    }

    public static TunnelSectionProfile CreateDSection(double width, double height) => CreateLegacyDSection(width, height);

    public static TunnelSectionProfile CreateInvertedD(double width, double height) =>
        CreateInvertedD(width, height, Math.Max(width / 2.0, height / 2.0));

    public static TunnelSectionProfile CreateModifiedHorseshoe(double r)
    {
        r = Math.Max(0.25, r);
        double area = ModifiedHorseshoeAreaCoefficient * r * r;
        double perimeter = ModifiedHorseshoePerimeterCoefficient * r;
        double baseHalf = ModifiedHorseshoeBCoefficient * r / 2.0;
        double aRef = ModifiedHorseshoeACoefficient * r;
        double top = aRef + r;
        double centerShift = top / 2.0;

        List<ProfilePoint> right =
        [
            new(0, top - centerShift, "crown"),
            new(0.50 * r, top - 0.10 * r - centerShift, "crown_side_arc"),
            new(0.92 * r, aRef + 0.35 * r - centerShift, "right_sidewall"),
            new(1.00 * r, aRef - centerShift, "right_sidewall"),
            new(0.95 * r, 0.35 * r - centerShift, "right_sidewall"),
            new(baseHalf, -centerShift, "corner")
        ];
        List<ProfilePoint> points = right.AsEnumerable().Reverse().Select(p => new ProfilePoint(-p.X, p.Y, p.Tag.Replace("right", "left", StringComparison.OrdinalIgnoreCase))).ToList();
        points.AddRange(right.Skip(1));
        points.Add(new ProfilePoint(-baseHalf, -centerShift, "bottom"));
        points = ClosePolygon(points);
        Dictionary<string, double> parameters = BoundsParameters(points);
        parameters["r"] = r;
        parameters["A"] = aRef;
        parameters["B"] = ModifiedHorseshoeBCoefficient * r;
        parameters["Radius"] = r;
        parameters["CoefficientArea"] = ModifiedHorseshoeAreaCoefficient;
        parameters["CoefficientPerimeter"] = ModifiedHorseshoePerimeterCoefficient;

        return new TunnelSectionProfile
        {
            TemplateId = "LEGACY_MODIFIED_HORSESHOE_IS4880",
            Shape = TunnelSectionShape.ModifiedHorseshoe,
            GeometryType = GeometryType.ModifiedHorseshoeTunnel,
            Width = ModifiedHorseshoeBCoefficient * r,
            Height = top,
            Area = area,
            Perimeter = perimeter,
            SampledBoundary = points,
            Parameters = parameters,
            Notes = "Legacy modified horseshoe kept only for backward-compatible project loading."
        };
    }

    public static TunnelSectionProfile CreateRectangular(double width, double height, GeometryType geometryType)
    {
        width = Math.Max(0.5, width);
        height = Math.Max(0.5, height);
        double half = width / 2.0;
        double bottomY = -height / 2.0;
        double topY = height / 2.0;
        List<ProfilePoint> points =
        [
            new(-half, bottomY, "corner"),
            new(half, bottomY, "corner"),
            new(half, topY, "corner"),
            new(-half, topY, "corner"),
            new(-half, bottomY, "corner")
        ];
        Dictionary<string, double> parameters = BoundsParameters(points);
        parameters["Radius"] = width / 2.0;
        return BuildProfile("LEGACY_RECTANGULAR", TunnelSectionShape.CustomPolyline, geometryType, points, parameters, "Legacy rectangular profile kept only for backward-compatible project loading.");
    }

    public static bool Contains(TunnelSectionProfile profile, double x, double y) =>
        ProfileGeometryUtils.Contains(profile.SampledBoundary, x, y);

    public static double SignedDistanceToBoundary(TunnelSectionProfile profile, double x, double y) =>
        ProfileGeometryUtils.SignedDistanceToBoundary(profile.SampledBoundary, x, y);

    public static ProfilePoint NearestBoundaryPoint(TunnelSectionProfile profile, double x, double y) =>
        ProfileGeometryUtils.NearestBoundaryPoint(profile.SampledBoundary, x, y);

    public static List<ProfilePoint> SampleBoundary(TunnelSectionProfile profile, double spacing)
    {
        if (profile.SampledBoundary.Count == 0 || spacing <= 0) return profile.SampledBoundary.ToList();
        List<ProfilePoint> samples = [];
        for (int i = 0; i < profile.SampledBoundary.Count - 1; i++)
        {
            ProfilePoint a = profile.SampledBoundary[i];
            ProfilePoint b = profile.SampledBoundary[i + 1];
            double length = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
            int count = Math.Max(1, (int)Math.Ceiling(length / spacing));
            for (int j = 0; j < count; j++)
            {
                double t = j / (double)count;
                samples.Add(new ProfilePoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Tag));
            }
        }
        return samples;
    }

    private static TunnelSectionProfile BuildProfile(
        string templateId,
        TunnelSectionShape shape,
        GeometryType geometryType,
        List<ProfilePoint> points,
        Dictionary<string, double> parameters,
        string notes)
    {
        double width = parameters.GetValueOrDefault("MaxX") - parameters.GetValueOrDefault("MinX");
        double height = parameters.GetValueOrDefault("MaxY") - parameters.GetValueOrDefault("MinY");
        return new TunnelSectionProfile
        {
            TemplateId = templateId,
            Shape = shape,
            GeometryType = geometryType,
            Width = width,
            Height = height,
            Area = ProfileGeometryUtils.PolygonArea(points),
            Perimeter = ProfileGeometryUtils.PolylinePerimeter(points),
            SampledBoundary = points,
            Parameters = parameters,
            Notes = notes
        };
    }

    private static List<ProfilePoint> ClosePolygon(List<ProfilePoint> points)
    {
        if (points.Count == 0) return points;
        ProfilePoint first = points[0];
        ProfilePoint last = points[^1];
        if (Math.Sqrt(Math.Pow(last.X - first.X, 2) + Math.Pow(last.Y - first.Y, 2)) > GeometryTolerance)
        {
            points.Add(first);
        }
        return points;
    }

    private static List<ProfilePoint> ArcPoints(ProfilePoint center, double radius, double startAngle, double endAngle, int divisions, bool includeStart, string tag)
    {
        List<ProfilePoint> points = [];
        int startIndex = includeStart ? 0 : 1;
        for (int i = startIndex; i <= divisions; i++)
        {
            double t = i / (double)divisions;
            double a = startAngle + t * (endAngle - startAngle);
            points.Add(new ProfilePoint(center.X + radius * Math.Cos(a), center.Y + radius * Math.Sin(a), tag));
        }
        return points;
    }

    private static List<ProfilePoint> LinePoints(ProfilePoint p1, ProfilePoint p2, int divisions, bool includeStart, string tag)
    {
        List<ProfilePoint> points = [];
        int startIndex = includeStart ? 0 : 1;
        for (int i = startIndex; i <= divisions; i++)
        {
            double t = i / (double)divisions;
            points.Add(new ProfilePoint(p1.X + t * (p2.X - p1.X), p1.Y + t * (p2.Y - p1.Y), tag));
        }
        return points;
    }

    private static double Angle(ProfilePoint center, ProfilePoint point) =>
        Math.Atan2(point.Y - center.Y, point.X - center.X);

    private static double EnsureCcwEnd(double startAngle, double endAngle)
    {
        while (endAngle <= startAngle)
        {
            endAngle += 2.0 * Math.PI;
        }
        return endAngle;
    }

    private static List<ProfilePoint> InvertPoints(double halfChord, double invertCornerY, double invertDish, int divisions)
    {
        ProfilePoint left = new(-halfChord, invertCornerY, "corner");
        ProfilePoint right = new(halfChord, invertCornerY, "corner");
        if (invertDish <= FlatInvertTolerance)
        {
            return LinePoints(left, right, divisions, false, "invert");
        }

        double lowY = invertCornerY - invertDish;
        double invertRadius = (halfChord * halfChord + invertDish * invertDish) / (2.0 * invertDish);
        ProfilePoint center = new(0, lowY + invertRadius);
        double startAngle = Angle(center, left);
        double endAngle = EnsureCcwEnd(startAngle, Angle(center, right));
        return ArcPoints(center, invertRadius, startAngle, endAngle, divisions, false, "invert");
    }

    private static Dictionary<string, double> BoundsParameters(IReadOnlyList<ProfilePoint> points)
    {
        IEnumerable<ProfilePoint> open = points.Count > 1 && Math.Abs(points[0].X - points[^1].X) < GeometryTolerance && Math.Abs(points[0].Y - points[^1].Y) < GeometryTolerance
            ? points.Take(points.Count - 1)
            : points;
        double minX = open.Min(p => p.X);
        double maxX = open.Max(p => p.X);
        double minY = open.Min(p => p.Y);
        double maxY = open.Max(p => p.Y);
        return new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            ["MinX"] = minX,
            ["MaxX"] = maxX,
            ["MinY"] = minY,
            ["MaxY"] = maxY,
            ["InsertionX"] = 0,
            ["InsertionY"] = 0
        };
    }
}
