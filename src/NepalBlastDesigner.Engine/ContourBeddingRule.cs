using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// ENG-35 / NTNU 2A-05 section 3.4: "For systematic jointing or bedding in the rock mass, the burden and
/// spacing of the contour holes should be reduced perpendicular to the bedding and increased parallel to
/// the bedding." The source gives no magnitude: k = 0.10 is an engineering approximation. The rule is applied
/// to contour SPACING along the perimeter only (spacing factor 1 + k*cos(2*gamma), gamma = acute angle between the
/// local perimeter tangent and the bedding trace on the face plane); contour burden geometry is not changed.
/// Only used when a dominant discontinuity set with dip and dip direction is mapped.
/// </summary>
internal sealed class ContourBeddingRule
{
    public const double K = 0.10;
    public const string Source = "NTNU 2A-05 section 3.4 (direction); k = 0.10 engineering approximation pending site calibration";

    public double ApparentDipDeg { get; private init; }
    /// <summary>Bedding trace angle in the face plane (x right, y up), radians from +x, negative = dips toward the right wall.</summary>
    public double LineAngleRad { get; private init; }
    public string SetDescription { get; private init; } = "";
    public bool MirrorSymmetric => ApparentDipDeg <= 5.0 || ApparentDipDeg >= 85.0;

    public static ContourBeddingRule? Resolve(DesignInput input)
    {
        GeologyDesignBasis basis = GeologyNormalizer.Normalize(input);
        DiscontinuitySet? set = basis.DiscontinuitySets.FirstOrDefault(s =>
            !string.IsNullOrWhiteSpace(s.OrientationResult.StrikeRelationToTunnel) && s.DipDirectionDeg is not null && s.DipAngleDeg is not null);
        if (set is null) return null;

        double dip = Math.Clamp(set.DipAngleDeg!.Value, 0, 90) * Math.PI / 180.0;
        double beta = (input.AzimuthDegrees + 90.0) * Math.PI / 180.0;          // right-wall direction = face-plane direction
        double c = Math.Cos(set.DipDirectionDeg!.Value * Math.PI / 180.0 - beta);
        // tan(a) = tan(dip) * |cos(DD - beta)|, written with atan2 so dip = 90 stays finite.
        double apparent = Math.Atan2(Math.Sin(dip) * Math.Abs(c), Math.Cos(dip));
        return new ContourBeddingRule
        {
            ApparentDipDeg = apparent * 180.0 / Math.PI,
            LineAngleRad = c >= 0 ? -apparent : apparent,
            SetDescription = string.Format(CultureInfo.InvariantCulture, "dominant {0} DD {1:0}/DA {2:0}, tunnel azimuth {3:0}",
                set.SetType, set.DipDirectionDeg.Value, set.DipAngleDeg.Value, input.AzimuthDegrees)
        };
    }

    /// <summary>f = 1 + k*cos(2*gamma): 1.10 parallel to the bedding trace, 0.90 perpendicular.</summary>
    public double Factor(double x, double y, double tangentAngleRad)
    {
        double d = Math.Abs(tangentAngleRad - LineAngleRad) % Math.PI;
        double gamma = d > Math.PI / 2 ? Math.PI - d : d;
        return 1.0 + K * Math.Cos(2.0 * gamma);
    }
}
