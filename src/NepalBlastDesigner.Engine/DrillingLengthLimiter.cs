using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

public static class DrillingLengthLimiter
{
    public static DrillingLengthLimitResult Evaluate(DesignInput input, GeometryResult geometry, CutMethod cutMethod)
    {
        DrillingLengthLimitResult result = new()
        {
            RequestedAdvance = input.Advance,
            MaximumRecommendedAdvance = Math.Max(0.1, input.MaxPracticalDepth),
            TotalDeviationM = Math.Max(0, input.CollaringErrorM) + Math.Max(0, input.AngularDeviationMPerM) * input.Advance
        };

        result.MaximumRecommendedAdvance = Math.Min(result.MaximumRecommendedAdvance, Math.Max(0.1, input.MaxPracticalDepth));
        if (input.Advance > input.MaxPracticalDepth)
        {
            result.Warnings.Add(new("W057", WarningSeverity.Warning, "Drawing section missing required drilling length data or advance exceeds equipment depth.", "Complete drilling inputs and reduce planned advance to equipment capacity."));
        }

        if (cutMethod == CutMethod.BurnParallel)
        {
            double requiredEmpty = input.Advance <= 2.5 ? 64 : input.Advance <= 4.0 ? 89 : 102;
            // ENG-29: W050 is retired. It compared deviation with 0.25 x 1.5 dg and fired on every default
            // round; W119 (CutValidityModule) now states the actual rock bridge against the actual deviation.
            if (input.EmptyHoleDiameter < requiredEmpty)
            {
                result.Warnings.Add(new("W051", WarningSeverity.Warning, "Empty-hole diameter is insufficient for planned burn-cut advance.", "Increase empty-hole diameter or reduce planned advance."));
            }
        }

        // Near-parallel field V (ENG-1): no half-width / flat-angle limit - holes stay ~85 deg to the face.
        if (cutMethod == CutMethod.Wedge && !VCutMethodEngine.IsNepalFieldStyle(input, geometry.Area))
        {
            double thetaAxis = Math.Clamp(input.VCutAngleAxisDeg, 5, 45) * Math.PI / 180.0;
            double availableHalfWidth = geometry.Width / 2.0 - Math.Max(0.1, input.BoundaryClearanceM);
            double aMax = availableHalfWidth / Math.Tan(thetaAxis);
            result.MaximumRecommendedAdvance = Math.Min(result.MaximumRecommendedAdvance, aMax);
            if (input.Advance > aMax)
            {
                result.Warnings.Add(new("W052", WarningSeverity.Warning, "Planned advance exceeds tunnel-width limit for selected V-cut angle.", "Reduce round length, increase available cut width, or select another cut type."));
            }
            // Same clamped angle the aMax geometry above uses, so warning and geometry agree.
            double thetaFace = 90.0 - Math.Clamp(input.VCutAngleAxisDeg, 5, 45);
            if (thetaFace < 60)
            {
                result.Warnings.Add(new("W053", WarningSeverity.Warning, "V-cut hole angle is too flat.", "Reduce round length or change cut type."));
            }
        }

        if (cutMethod is CutMethod.Pyramid or CutMethod.ShaftSpecific)
        {
            double thetaAxis = Math.Clamp(input.VCutAngleAxisDeg, 5, 45) * Math.PI / 180.0;
            double availableRadius = Math.Min(geometry.Width, geometry.Height) / 2.0 - Math.Max(0.1, input.BoundaryClearanceM);
            double aMax = availableRadius / Math.Tan(thetaAxis);
            result.MaximumRecommendedAdvance = Math.Min(result.MaximumRecommendedAdvance, aMax);
            if (input.Advance > aMax)
            {
                result.Warnings.Add(new("W054", WarningSeverity.Warning, "Planned advance exceeds geometry limit for pyramid/diamond cut.", "Reduce advance or change cut type."));
            }
        }

        result.MaximumRecommendedAdvance = Math.Round(result.MaximumRecommendedAdvance, 2);
        result.TotalDeviationM = Math.Round(result.TotalDeviationM, 3);
        return result;
    }
}
