using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

public static class StructuralOrientationAnalyzer
{
    public static double AcuteAngleDifferenceDeg(double a, double b)
    {
        double diff = Math.Abs((a - b + 540.0) % 360.0 - 180.0);
        return diff > 90.0 ? 180.0 - diff : diff;
    }

    public static StructuralOrientationResult Analyse(double tunnelAzimuthDeg, DiscontinuitySet set)
    {
        if (set.DipDirectionDeg is null || set.DipAngleDeg is null) return new StructuralOrientationResult();

        double dipDirection = Normalize(set.DipDirectionDeg.Value);
        double dip = Math.Clamp(set.DipAngleDeg.Value, 0, 90);
        double strike = Normalize(dipDirection - 90.0);
        double strikeAngle = AcuteAngleDifferenceDeg(strike, tunnelAzimuthDeg);
        // Full 0-180 angle (not the acute fold) so that "along" and "against" the advance are distinguishable.
        double dipToDrive = Math.Abs((dipDirection - Normalize(tunnelAzimuthDeg) + 540.0) % 360.0 - 180.0);
        bool strikeAcross = strikeAngle > 45.0;
        bool drivesWithDip = dipToDrive < 90.0;
        string strikeRelation = strikeAngle <= 30 ? "parallel" : strikeAngle <= 60 ? "oblique" : "across";
        string dipClass = dip <= 30 ? "gentle" : dip <= 60 ? "moderate" : "steep";
        string dipRelation = dipToDrive <= 45 ? "dipping generally along tunnel advance" :
            dipToDrive >= 135 ? "dipping generally opposite tunnel advance" :
            "dipping generally toward sidewall/cross direction";

        double rightWallNormal = Normalize(tunnelAzimuthDeg + 90.0);
        double leftWallNormal = Normalize(tunnelAzimuthDeg + 270.0);
        double dipToRight = AcuteAngleDifferenceDeg(dipDirection, rightWallNormal);
        double dipToLeft = AcuteAngleDifferenceDeg(dipDirection, leftWallNormal);
        string vulnerableSide = "";
        if (dipToRight < 45) vulnerableSide = "right wall";
        if (dipToLeft < 45) vulnerableSide = string.IsNullOrWhiteSpace(vulnerableSide) ? "left wall" : "left/right wall";
        if (dip <= 30 && strikeRelation == "across") vulnerableSide = string.IsNullOrWhiteSpace(vulnerableSide) ? "crown" : vulnerableSide + " and crown";
        if (string.IsNullOrWhiteSpace(vulnerableSide)) vulnerableSide = "none";

        StructuralOrientationResult result = new()
        {
            StrikeDeg = Math.Round(strike, 1),
            StrikeTunnelAngleDeg = Math.Round(strikeAngle, 1),
            StrikeRelationToTunnel = strikeRelation,
            DipClass = dipClass,
            DipDirectionToDriveAngleDeg = Math.Round(dipToDrive, 1),
            DipDirectionRelationToDrive = dipRelation,
            VulnerableSide = vulnerableSide,
            DrivesWithDip = drivesWithDip,
            Basis = Basis
        };
        result.OrientationClass = Classify(dip, strikeAcross, drivesWithDip);
        result.RmrOrientationAdjustment = RmrAdjustment(result.OrientationClass);
        ApplyFactors(result, dip, strikeAcross);
        return result;
    }

    public const string Basis =
        "Bieniawski (1989) RMR89 joint-orientation classes for tunnels (DoED Nepal Guideline Table 3-8 reproduces the same table; DoED is not the basis); NTNU 2A-05; Langefors & Kihlstrom; Konya; Chakraborty et al. 1994. Magnitudes are engineering approximations pending site calibration.";

    // Values come from the RMR89 tunnel joint-orientation parameter (Rmr89Catalog.OrientationTunnels).
    private static int RmrAdjustment(string orientationClass) =>
        Rmr89Catalog.OrientationTunnels.Bands.First(b => b.Label.Equals(orientationClass, StringComparison.OrdinalIgnoreCase)).Rating;

    private static string Classify(double dip, bool strikeAcross, bool drivesWithDip)
    {
        if (dip <= 20) return "fair";
        bool steep = dip >= 45;
        if (strikeAcross)
        {
            if (drivesWithDip) return steep ? "very favourable" : "favourable";
            return steep ? "fair" : "unfavourable";
        }
        return steep ? "very unfavourable" : "fair";
    }

    private static void ApplyFactors(StructuralOrientationResult r, double dip, bool strikeAcross)
    {
        string cls = r.OrientationClass;
        string head = $"RMR89 orientation: {cls} ({r.RmrOrientationAdjustment}). ";
        bool steep = dip >= 45;

        if (dip <= 20)
        {
            r.Notes.Add(head + "Flat bedding: NTNU 2A-05 section 3.4 - contour spacing is reduced perpendicular to the bedding and increased parallel to it, by position around the perimeter (spacing x (1 + 0.10*cos(2*gamma)), gamma = angle between the perimeter and the bedding trace on the face; k = 0.10 is an engineering approximation; no uniform factor; contour burden is not changed in this version). Crown overbreak risk (Yahyaoui 2018).");
        }
        else if (!strikeAcross && steep)
        {
            r.PullFactor = 0.90;
            r.RoundLengthFactor = 0.90;
            r.CutChargeFactor = 1.05;
            r.Notes.Add(head + "Direction from NTNU 2A-05 section 2.1 (fracturing parallel to the tunnel axis reduces blastability) and Chakraborty et al. 1994 (more holes needed when joints are parallel to the axis); magnitude is an engineering approximation capped at 10% pending site calibration.");
            string side = r.VulnerableSide is "" or "none" ? "sidewall" : r.VulnerableSide;
            r.Notes.Add(head + $"Overbreak warning: steep structure parallel to the axis can release wedges from the {side}; no overbreak multiplier is applied (OverbreakFactor stays 1.0).");
        }
        else if (strikeAcross && r.DrivesWithDip && steep)
        {
            r.StopingChargeFactor = 0.95;
            r.Notes.Add(head + "Langefors & Kihlstrom: stratification about perpendicular to the holes breaks more easily - reduced bottom charge, and burden and spacing may be increased 10-15%; the 0.95 stoping charge factor is an engineering approximation of the reduced bottom charge.");
        }
        else if (strikeAcross && !r.DrivesWithDip && !steep)
        {
            r.RoundLengthFactor = 0.95;
            r.PullFactor = 0.95;
            r.Notes.Add(head + "Konya: when firing against the dip the burden at the face may need reduction; magnitude is an engineering approximation.");
        }
        else
        {
            string note = head + "No factor change applied.";
            if (strikeAcross && !r.DrivesWithDip && steep) note += " Konya: firing against the dip, burden at the face may need reduction.";
            r.Notes.Add(note);
        }
    }

    private static double Normalize(double value) => (value % 360.0 + 360.0) % 360.0;
}
