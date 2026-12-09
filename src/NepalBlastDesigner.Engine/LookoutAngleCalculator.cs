using System.Globalization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

public static class LookoutAngleCalculator
{
    public static LookoutAngleResult Evaluate(DesignInput input, double holeLengthM)
    {
        double angle = input.LookoutAngle;
        double toeOffset = holeLengthM * Math.Sin(angle * Math.PI / 180.0);
        LookoutAngleResult result = new()
        {
            LookoutAngleDeg = angle,
            HoleLengthM = holeLengthM,
            ToeOffsetM = Math.Round(toeOffset, 3),
            AllowedOverbreakM = input.OverbreakAllowance
        };

        if (Math.Abs(angle) < 0.001)
        {
            result.Warnings.Add(new("W055", WarningSeverity.Warning, "Zero lookout angle may reduce tunnel section after each round.", "Use a normal lookout angle around 2 to 4 degrees unless the engineer approves otherwise."));
        }

        // ENG-29: W055 had two meanings. W055 now means only "zero lookout"; an angle outside 2-4 deg is W141 (Info).
        if (Math.Abs(angle) > 0.001 && (angle < 2 || angle > 4))
        {
            result.Warnings.Add(new("W141", WarningSeverity.Info, string.Create(CultureInfo.InvariantCulture, $"Lookout angle {angle:0.#} deg is outside the normal 2 to 4 degree range."), "Review contour drilling geometry and tunnel profile control."));
        }

        // ENG-29: the toe offset at a normal 2-4 deg lookout exceeds a small overbreak allowance on most rounds,
        // which is expected and unavoidable. W056 is a Warning only when the angle is above 4 deg or the toe
        // offset exceeds the allowance by more than 0.10 m; otherwise it is an Info note.
        if (input.OverbreakAllowance > 0 && Math.Abs(toeOffset) > input.OverbreakAllowance)
        {
            double excess = Math.Abs(toeOffset) - input.OverbreakAllowance;
            WarningSeverity severity = Math.Abs(angle) > 4 || excess > 0.10 ? WarningSeverity.Warning : WarningSeverity.Info;
            result.Warnings.Add(new("W056", severity,
                string.Create(CultureInfo.InvariantCulture, $"Lookout toe offset {Math.Abs(toeOffset):0.000} m exceeds the overbreak allowance {input.OverbreakAllowance:0.000} m (lookout {angle:0.#} deg, hole length {holeLengthM:0.00} m)."),
                "Reduce lookout angle, reduce hole length, or revise the profile allowance."));
        }

        return result;
    }
}
