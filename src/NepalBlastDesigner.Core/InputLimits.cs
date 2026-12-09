using System.Globalization;

namespace NepalBlastDesigner.Core;

/// <summary>
/// One hard limit on a numeric design input (ENG-40). A hard limit marks a value that is physically
/// impossible or meaningless (negative density, a 300 % coupling ratio, a 120 degree dip angle). It is
/// not an engineering preference: the typical ranges in <see cref="DesignInputGuide"/> are advice, these
/// are the values <c>DesignEngine.Validate</c> rejects.
/// </summary>
/// <param name="Key"><see cref="DesignInput"/> property name, or <c>Explosive.</c> + the product property name.</param>
/// <param name="Min">Lowest allowed value.</param>
/// <param name="Max">Highest allowed value.</param>
/// <param name="MinInclusive">True when <paramref name="Min"/> itself is allowed.</param>
/// <param name="MaxInclusive">True when <paramref name="Max"/> itself is allowed.</param>
/// <param name="AllowsNaN">True for an optional input that defaults to NaN meaning "not entered".</param>
/// <param name="AllowsZero">True when 0 is allowed even though it lies outside the range (0 = not logged or automatic).</param>
/// <param name="AllowedValues">When set, only these values are allowed (a short list of choices).</param>
/// <param name="Reason">One-line reason the limit is a hard limit.</param>
public sealed record InputLimit(
    string Key,
    double Min,
    double Max,
    bool MinInclusive,
    bool MaxInclusive,
    bool AllowsNaN,
    bool AllowsZero,
    IReadOnlyList<double>? AllowedValues,
    string Reason)
{
    public bool Contains(double value)
    {
        if (double.IsNaN(value)) return AllowsNaN;
        if (double.IsInfinity(value)) return false;
        if (AllowedValues is not null) return AllowedValues.Contains(value);
        if (AllowsZero && value == 0) return true;
        bool aboveMin = MinInclusive ? value >= Min : value > Min;
        bool belowMax = MaxInclusive ? value <= Max : value < Max;
        return aboveMin && belowMax;
    }

    /// <summary>The rule as a phrase for "must be ...", for example "greater than 0 and at most 10".</summary>
    public string Rule
    {
        get
        {
            if (AllowedValues is not null) return "one of " + string.Join(", ", AllowedValues.Select(Num));
            string range = (double.IsNegativeInfinity(Min), double.IsPositiveInfinity(Max)) switch
            {
                (false, false) when MinInclusive && MaxInclusive => $"between {Num(Min)} and {Num(Max)} (inclusive)",
                (false, false) => $"{(MinInclusive ? "at least" : "greater than")} {Num(Min)} and {(MaxInclusive ? "at most" : "less than")} {Num(Max)}",
                (false, true) => $"{(MinInclusive ? "at least" : "greater than")} {Num(Min)}",
                (true, false) => $"{(MaxInclusive ? "at most" : "less than")} {Num(Max)}",
                _ => "a finite number"
            };
            if (AllowsZero) range = "0 (not entered) or " + range;
            if (AllowsNaN) range += ", or left blank";
            return range;
        }
    }

    private static string Num(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
}

/// <summary>
/// The hard physical and logical limits of the numeric design inputs, keyed like
/// <see cref="DesignInputGuide"/>. Inputs that are retired, workflow flags, record-only or
/// report-only have no entry here: they are only checked for NaN and infinity.
/// </summary>
public static class InputLimits
{
    public static IReadOnlyList<InputLimit> Entries { get; } = Build();

    private static readonly Dictionary<string, InputLimit> ByKey = Entries.ToDictionary(e => e.Key, StringComparer.OrdinalIgnoreCase);

    public static InputLimit? Find(string? key) =>
        !string.IsNullOrEmpty(key) && ByKey.TryGetValue(key, out InputLimit? limit) ? limit : null;

    private static List<InputLimit> Build()
    {
        List<InputLimit> e = [];
        // (min, max) inclusive both ends.
        void Range(string key, double min, double max, string reason) =>
            e.Add(new(key, min, max, true, true, false, false, null, reason));
        // Min exclusive (value must be above it), max inclusive.
        void Positive(string key, double max, string reason) =>
            e.Add(new(key, 0, max, false, true, false, false, null, reason));
        // Both ends exclusive.
        void Open(string key, double min, double max, string reason) =>
            e.Add(new(key, min, max, false, false, false, false, null, reason));
        // 0 is allowed as "not entered / automatic", otherwise (min, max].
        void ZeroOr(string key, double min, double max, string reason) =>
            e.Add(new(key, min, max, true, true, false, true, null, reason));
        void OptionalAngle(string key, double max, string reason) =>
            e.Add(new(key, 0, max, true, true, true, false, null, reason));

        // ---- Placement and section ---------------------------------------------------------
        Range("AzimuthDegrees", 0, 360, "a compass bearing is 0 to 360 degrees");
        Range("GradientPercent", -100, 100, "a gradient steeper than 100 % (45 degrees) is not a tunnel gradient");
        Positive("Width", 50, "a section must have a width, and no tunnel section is wider than 50 m");
        Positive("Height", 50, "a section must have a height, and no tunnel section is higher than 50 m");
        Range("ArchRadius", 0, 100, "a radius cannot be negative; 0 = default for the shape");
        Range("SidewallHeight", 0, 50, "a wall height cannot be negative");
        Range("InvertDish", 0, 50, "a dish depth cannot be negative; 0 = flat");
        Range("SidewallRadius", 0, 200, "a radius cannot be negative; 0 = default for the shape");
        Positive("Advance", 20, "a round must advance, and no drill steel reaches 20 m");
        Range("OverbreakAllowance", 0, 5, "overbreak cannot be negative");

        // ---- Geology -------------------------------------------------------------------------
        Positive("RockDensityGcm3", 10, "density must be positive and no rock exceeds 10 g/cm3");
        Positive("TensileStrengthMpa", 200, "strength must be positive and no intact rock exceeds 200 MPa in tension");
        Positive("YoungsModulusGpa", 1200, "a modulus must be positive and no rock exceeds 1200 GPa");
        Range("PWaveVelocityMS", 0, 10000, "a velocity cannot be negative; 0 = use 4500 m/s");
        Range("UCS", 0, 1000, "a strength cannot be negative and no rock exceeds 1000 MPa; 0 = not entered");
        Positive("ProtodyakonovF", 100, "f must be positive (about UCS / 10, so at most 100)");
        Range("RMR", 0, 100, "RMR is a 0 to 100 rating; 0 = not logged");
        ZeroOr("QValue", 0.001, 1000, "Barton Q spans 0.001 to 1000; 0 = not logged");
        Range("RockMassQualityClass", 0, 6, "classes are I to VI; 0 = resolve from Q or RMR");
        Range("RQD", 0, 100, "RQD is a percentage");
        Range("Jn", 0.5, 20, "outside the Barton Jn table (0.5 to 20)");
        Range("Jr", 0.5, 4, "outside the Barton Jr table (0.5 to 4)");
        Range("Ja", 0.75, 20, "outside the Barton Ja table (0.75 to 20)");
        Range("Jw", 0.05, 1, "outside the Barton Jw table (0.05 to 1)");
        Range("SRF", 0.5, 400, "outside the Barton SRF table (0.5 to 400)");
        Positive("JointSpacing", 100, "a spacing must be positive");
        OptionalAngle("DominantDipDirectionDeg", 360, "a dip direction is a bearing, 0 to 360 degrees");
        OptionalAngle("DominantDipAngleDeg", 90, "a dip angle is 0 to 90 degrees");
        Range("MajorLithologicalContacts", 0, 100, "a count cannot be negative");

        // ---- Drilling and cut -----------------------------------------------------------------
        Positive("HoleDiameter", 200, "a hole must have a diameter, and no tunnel blast hole exceeds 200 mm");
        ZeroOr("EmptyHoleDiameter", 0.001, 500, "a relief hole diameter cannot be negative and none exceeds 500 mm; 0 = default 102 mm");
        Range("EmptyHoleCount", 0, 20, "a count cannot be negative; 0 = automatic");
        Positive("MaxPracticalDepth", 30, "a drilling depth must be positive");
        Range("CollaringErrorM", 0, 1, "an error distance cannot be negative");
        Range("AngularDeviationMPerM", 0, 0.5, "a deviation cannot be negative, and 0.5 m/m is a 27 degree error");
        Range("BoundaryClearanceM", 0, 5, "a clearance cannot be negative");
        Open("VCutAngleAxisDeg", 0, 90, "a wedge hole must be inclined to the axis, between 0 and 90 degrees");
        Range("DrillingAccuracyPercent", 0, 100, "a percentage");
        e.Add(new("LookoutAngle", 0, 90, true, false, false, false, null, "an outward angle is 0 to below 90 degrees"));

        // ---- Charging ---------------------------------------------------------------------------
        e.Add(new("CouplingRatio", 0, 1, false, true, false, false, null, "a cartridge cannot be wider than the hole, so the ratio is above 0 and at most 1"));
        Positive("CutChargeMultiplier", 5, "a factor on charge must be positive");
        Positive("StopingChargeMultiplier", 5, "a factor on charge must be positive");
        Positive("ContourChargeMultiplier", 5, "a factor on charge must be positive");
        Positive("LifterChargeMultiplier", 5, "a factor on charge must be positive");

        // ---- Firing and vibration ------------------------------------------------------------
        e.Add(new("CutIntervalMs", 0, 100, true, true, false, false, [0, 50, 75, 100],
            "multiples of the 25 ms MS step inside the NTNU 2A-05 sec. 5.11 band of 50-100 ms; 0 = method default"));
        Positive("MaxChargePerDelay", 10000, "a charge limit must be positive");
        Positive("VibrationDistance", 100000, "a distance must be positive");
        Positive("PpvSiteConstantK", 100000, "a site constant must be positive");
        Positive("PpvAttenuationAlpha", 5, "an attenuation exponent must be positive");
        Range("PpvLimit", 0, 10000, "a velocity limit cannot be negative; 0 = no limit");
        Positive("MuckingOversizeLimitM", 10, "a block size must be positive");
        Range("DamageCriticalPpvMms", 0, 100000, "a velocity cannot be negative; 0 = derive from rock properties");
        Positive("DamagePpvConstantK", 100, "a site constant must be positive");
        Positive("DamagePpvExponentA", 2, "an exponent must be positive");
        Positive("DamagePpvExponentB", 3, "an exponent must be positive");
        Positive("DamageChargeSegmentLengthM", 5, "an integration step must be positive");

        // ---- Explosive product -------------------------------------------------------------------
        string x = DesignInputGuide.ExplosivePrefix;
        Positive(x + "Density", 3000, "density must be positive and no explosive exceeds 3000 kg/m3");
        Positive(x + "CartridgeDiameter", 300, "a cartridge must have a diameter, and none exceeds 300 mm");
        Range(x + "CartridgeLength", 0, 5000, "a length cannot be negative");
        Range(x + "CartridgeMass", 0, 50, "a mass cannot be negative; 0 = work it out from length, diameter and density");
        Positive(x + "RWS", 500, "a strength relative to ANFO must be positive");

        return e;
    }
}
