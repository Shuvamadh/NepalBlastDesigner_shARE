namespace NepalBlastDesigner.Core;

/// <summary>
/// V-cut specific-charge design/field anchors (FABLE5 S1c, owner decision 2026-07-17): the
/// V-cut path's PRIMARY specific-charge target. DoED Table 6-9 is an explosive-QUANTITY-
/// ESTIMATION guideline, not a blast DESIGN standard, so it no longer sets the target for either
/// cut method - see <see cref="NepalBlastDesigner.Engine.SpecificChargeTargetCalculator"/>. This
/// catalog anchors the V-cut path to two real, cited data points and log-linear-interpolates/
/// extrapolates between and beyond them, exactly mirroring the interpolation style already used
/// for the NTNU envelope (<c>NtnuMethodEngine.SpecificChargeTarget</c>).
///
/// Anchor 1 (mid face, ~45-46 m2, Class I-IV all measured): "FR-01 field round sheet", Himalayan
/// headrace V-cut field rounds - SC 1.25/1.23/1.17/1.08 kg/m3 for Class I/II/III/IV respectively
/// (already the basis for the golden case in ENGINE_GOLDEN_CASES.md).
///
/// Anchor 2 (larger face, RMR 52-59 ~ Class III per DoED Table 6-7's normalized ranges): Lee,
/// Jong, Jeon, Choi &amp; Kim, "The Computerized Design Program for Tunnel Blasting", ISEE 2005G
/// Volume 1 pp. 309-315, Table 2 - four highway-tunnel V-cut test rounds, SC 0.820/0.879/0.828/
/// 0.825 kg/m3 (average 0.838). <b>The source paper does not state this tunnel's cross-sectional
/// area.</b> A two-lane highway tunnel cross-section of ~70 m2 is used here as a documented
/// ENGINEERING ESTIMATE, not itself a citation - chosen because this round's hole count
/// (115-130) is materially higher than FR-01's (100-111 at ~45-46 m2), consistent with a larger
/// face. Every value derived using this anchor is traced with this caveat, not hidden.
///
/// Anchor 0 (small face, ENG-12, 2026-09-25): FR-02 construction drawing
/// (contractor drawing, 2021), embedded "Table of blasting parameters of tunnel
/// type II and type III surrounding rock": two-stage field V-cut, 76 holes, 98.744 kg, excavation
/// area 23.171 m2, footage 2.7 m, unit explosive amount 1.58 kg/m3. Taken as Class II-III; its ratio
/// to FR-01's Class II-III mean (1.58 / 1.20) is applied to every class at and below 23.17 m2 and
/// tapers linearly to 1.0 at FR-01's 45.65 m2. Below 23.17 m2 the value is held flat (Bhandari 1997
/// Fig 13.7a, 8.3 m2 V-cut in granite at 1.52 kg/m3, does not support a steep rise) and the
/// verification matrix keeps that range as BELOW_ANCHOR_DOMAIN (WARN-only).
///
/// Classes V/VI (good blastability) have no published V-cut anchor at any face size in either
/// source - extrapolated linearly using FR-01's own observed per-class step (~-0.057 kg/m3 per
/// class from I to IV), flagged as extrapolation in the trace.
/// </summary>
public static class VCutFieldChargeCatalog
{
    public const string Fr01Citation = "FR-01 (Himalayan headrace V-cut field rounds, Classes I-IV, area ~45-46 m2)";
    public const string LeeCitation = "Lee, Jong, Jeon, Choi & Kim 2002, ISEE 2005G Volume 1 pp.309-315, Table 2 (highway tunnel V-cut test rounds, RMR 52-59); face area ~70 m2 is an ENGINEERING ESTIMATE for a two-lane highway tunnel, not stated in the source";

    private const double Fr01AreaM2 = 45.65; // average of 45.2, 45.2, 46.2, 45.6
    private const double Fr01ScClassI = 1.25;
    private const double Fr01ScClassII = 1.23;
    private const double Fr01ScClassIII = 1.17;
    private const double Fr01ScClassIV = 1.08;
    private const double Fr01PerClassStep = (Fr01ScClassIV - Fr01ScClassI) / 3.0; // ~-0.0567 kg/m3 per class

    public const string Fr02Citation = "FR-02 blasting design (contractor drawing, 2021) parameter table: 23.171 m2, 2.7 m pull, 98.744 kg, 1.58 kg/m3, rock type II-III";
    public const double Fr02AreaM2 = 23.171;
    private const double Fr02Sc = 1.58;
    private const double Fr02Ratio = Fr02Sc / ((Fr01ScClassII + Fr01ScClassIII) / 2.0);

    private const double LeeAreaM2 = 70.0; // engineering estimate, NOT in the source - see class doc
    private const double LeeScClassIII = 0.838; // average of Table 2's four rounds (0.820,0.879,0.828,0.825)

    /// <summary>Returns (target SC kg/m3, human-readable basis string citing which anchor(s) and
    /// whether extrapolation was used) for the V-cut path's primary specific-charge target.</summary>
    public static (double ScKgPerM3, string Basis) EstimateTarget(double faceAreaM2, int rockClass)
    {
        int clampedClass = Math.Clamp(rockClass, 1, 6);
        bool classExtrapolated = clampedClass > 4;
        double fr01Sc = clampedClass switch
        {
            1 => Fr01ScClassI,
            2 => Fr01ScClassII,
            3 => Fr01ScClassIII,
            4 => Fr01ScClassIV,
            5 => Fr01ScClassIV + Fr01PerClassStep,
            _ => Fr01ScClassIV + 2 * Fr01PerClassStep
        };
        string classNote = classExtrapolated
            ? $" (Class {clampedClass} extrapolated beyond FR-01's published Class I-IV range using FR-01's own {Fr01PerClassStep:0.###} kg/m3 per-class step)"
            : "";

        if (faceAreaM2 <= Fr02AreaM2)
        {
            return (Math.Round(fr01Sc * Fr02Ratio, 3),
                $"{Fr02Citation}; Class {clampedClass} = FR-01 Class {clampedClass} x {Fr02Ratio:0.###} (face {faceAreaM2:0.#} m2 <= {Fr02AreaM2:0.#} m2, held flat below the anchor){classNote}");
        }
        if (faceAreaM2 <= Fr01AreaM2)
        {
            double ts = (faceAreaM2 - Fr02AreaM2) / (Fr01AreaM2 - Fr02AreaM2);
            double ratio = Fr02Ratio + ts * (1.0 - Fr02Ratio);
            return (Math.Round(fr01Sc * ratio, 3),
                $"Linear interpolation between {Fr02Citation} ({Fr02AreaM2:0.#} m2) and {Fr01Citation} ({Fr01AreaM2:0.#} m2), Class {clampedClass}, ratio {ratio:0.###}{classNote}");
        }

        // Beyond FR-01's face size: log-linear-interpolate/extrapolate toward Lee's large-face
        // anchor using the real observed Class-III ratio (Lee/FR-01 = 0.838/1.17), applied
        // proportionally to every class since Lee's paper does not break its result out by class.
        double leeRatio = LeeScClassIII / Fr01ScClassIII;
        if (faceAreaM2 >= LeeAreaM2)
        {
            return (Math.Round(fr01Sc * leeRatio, 3),
                $"{LeeCitation}; Class {clampedClass} scaled by the observed Class-III Lee/FR-01 ratio ({leeRatio:0.###}) - face {faceAreaM2:0.#} m2 >= the ~{LeeAreaM2:0.#} m2 estimate, extrapolated flat beyond it{classNote}");
        }

        double t = (faceAreaM2 - Fr01AreaM2) / (LeeAreaM2 - Fr01AreaM2);
        double interpolatedRatio = 1.0 + t * (leeRatio - 1.0);
        return (Math.Round(fr01Sc * interpolatedRatio, 3),
            $"Log-linear interpolation between {Fr01Citation} (face {Fr01AreaM2:0.#} m2) and {LeeCitation} (face ~{LeeAreaM2:0.#} m2 estimate), Class {clampedClass}{classNote}");
    }
}
