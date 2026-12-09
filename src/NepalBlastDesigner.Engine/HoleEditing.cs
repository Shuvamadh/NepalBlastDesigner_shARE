using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

namespace NepalBlastDesigner.Engine;

/// <summary>Values entered for one hole in the hole editor, already parsed.</summary>
public sealed record HoleEditValues(
    HoleGroupType Group, double X, double Y, double Length, double Diameter, double Angle,
    double ChargeKg, double StemLength, double DelayNumber);

/// <summary>
/// UI-24: shared rules for manual hole edits, kept out of the WinForms dialog so they can be tested.
/// </summary>
public static class HoleEditing
{
    /// <summary>Largest hole length accepted from the editor, in metres (well above any round this tool designs).</summary>
    public const double MaxLengthM = 60.0;
    /// <summary>Largest hole diameter accepted from the editor, in millimetres.</summary>
    public const double MaxDiameterMm = 500.0;
    /// <summary>The angle is the deviation from the tunnel axis; BottomAdvance = L cos(angle), so it must stay well below 90 degrees.</summary>
    public const double MaxAbsAngleDegrees = 85.0;
    /// <summary>Largest detonator interval number accepted (the catalogue's LP series is open-ended; this only stops typing errors).</summary>
    public const int MaxDelayNumber = 200;

    /// <summary>
    /// Strict number parse: invariant culture first, then the current culture; NaN, Infinity and
    /// blank text are rejected. Returns false instead of falling back to an old value.
    /// </summary>
    public static bool TryParseNumber(string? text, out double value)
    {
        value = 0;
        string t = (text ?? "").Trim();
        if (t.Length == 0) return false;
        if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) &&
            !double.TryParse(t, NumberStyles.Float, CultureInfo.CurrentCulture, out v)) return false;
        if (!double.IsFinite(v)) return false;
        value = v;
        return true;
    }

    /// <summary>
    /// Checks edited values. The collar is tested against the same section profile the engine uses for
    /// W072/W087 (<c>TunnelSectionCatalog.Build(input)</c> and <c>TunnelSectionCatalog.Contains</c>);
    /// pass <paramref name="checkCollar"/> false when X and Y are unchanged so an existing boundary hole can still be edited.
    /// </summary>
    public static List<string> Validate(DesignInput? input, HoleEditValues v, bool checkCollar)
    {
        List<string> errors = [];
        if (!double.IsFinite(v.Length) || v.Length <= 0 || v.Length > MaxLengthM) errors.Add($"Hole length must be greater than zero and at most {MaxLengthM:0} m.");
        if (!double.IsFinite(v.Diameter) || v.Diameter <= 0 || v.Diameter > MaxDiameterMm) errors.Add($"Hole diameter must be greater than zero and at most {MaxDiameterMm:0} mm.");
        if (!double.IsFinite(v.Angle) || Math.Abs(v.Angle) > MaxAbsAngleDegrees) errors.Add($"Angle must be between -{MaxAbsAngleDegrees:0} and {MaxAbsAngleDegrees:0} degrees.");
        if (!double.IsFinite(v.ChargeKg) || v.ChargeKg < 0) errors.Add("Charge cannot be negative.");
        if (!double.IsFinite(v.StemLength) || v.StemLength < 0) errors.Add("Stem length cannot be negative.");
        else if (double.IsFinite(v.Length) && v.Length > 0 && v.StemLength > v.Length) errors.Add("Stem length cannot be longer than the hole.");
        if (!double.IsFinite(v.DelayNumber) || v.DelayNumber < 0 || v.DelayNumber > MaxDelayNumber || v.DelayNumber != Math.Round(v.DelayNumber))
            errors.Add($"Delay must be a whole number from 0 to {MaxDelayNumber}.");
        if (!double.IsFinite(v.X) || !double.IsFinite(v.Y)) errors.Add("X and Y must be finite numbers.");
        else if (checkCollar && input is not null)
        {
            try
            {
                TunnelSectionProfile section = TunnelSectionCatalog.Build(input);
                if (!TunnelSectionCatalog.Contains(section, v.X, v.Y)) errors.Add("The collar (X, Y) lies outside the tunnel section.");
            }
            catch (ArgumentException)
            {
                // Section cannot be built: the engine reports it (W070); do not block the edit here.
            }
        }
        return errors;
    }

    /// <summary>
    /// Recomputes bottom and real-world coordinates of the given holes with the engine's own toe rule
    /// (contour and lifter holes toe along the outward section normal, others sideways by the signed angle).
    /// </summary>
    public static void UpdateCoordinates(DesignInput input, IEnumerable<BlastHole> holes) =>
        PatternLayoutUtil.AssignGlobalCoordinates(input, holes.ToList());
}
