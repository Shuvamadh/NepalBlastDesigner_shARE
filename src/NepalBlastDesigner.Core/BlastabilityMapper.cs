namespace NepalBlastDesigner.Core;

/// <summary>
/// Maps the geology information Nepali tunnel engineers actually have on hand to the single
/// blastability class that drives pattern density.
///
/// Three input levels, all optional beyond the first:
///   1. Rock type only          -> suggested class from NTNU SPR rock-type experience.
///   2. General quality class   -> user picks good/medium/poor directly.
///   3. Q-system tunnel logging -> RQD, Jn, Jr, Ja, Jw, SRF -> Q -> class.
///
/// Basis:
///  - SPR rock-type experience (Log & Moger 1997; secondary citation, engineering approximation): mica-rich foliated
///    rocks (schist, phyllite, slate) blast easily (low charge demand); massive quartzite and
///    granite have high charge demand.
///  - Nepali field trend (Shrestha et al. 2023, FR-06): higher Q-class rounds used
///    higher specific charge (Q 1-4: ~2.6 kg/m3) than very poor rock (Q 0.02-0.1: ~2.05 kg/m3) -
///    massive rock demands more explosive; weak rock needs less charge and shorter pulls.
///
/// IMPORTANT: blastability here means CHARGE DEMAND, not rock mass stability. Very poor rock
/// (low Q) blasts easily but needs short rounds and quick support - the engines emit warnings
/// for that separately.
/// </summary>
public static class BlastabilityMapper
{
    /// <summary>Q = (RQD/Jn) * (Jr/Ja) * (Jw/SRF). Returns 0 when inputs are incomplete.</summary>
    public static double ComputeQ(double rqdPercent, double jn, double jr, double ja, double jw, double srf)
    {
        if (rqdPercent <= 0 || jn <= 0 || jr <= 0 || ja <= 0 || jw <= 0 || srf <= 0) return 0;
        return rqdPercent / jn * (jr / ja) * (jw / srf);
    }

    /// <summary>
    /// Q to charge-demand class, the same mapping the engine uses (ENG-28): Q to rock class I-VI
    /// (<see cref="RockClassFromQ"/>), then class to charge demand (<see cref="ChargeDemandFromRockClass"/>).
    /// Class I-II (Q &gt;= 10) Poor, III-IV (Q 0.1-10) Medium, V-VI (Q &lt; 0.1) Good.
    /// </summary>
    public static SprBlastability FromQ(double q) => ChargeDemandFromRockClass(RockClassFromQ(q));

    public static string DescribeQClass(double q) => q switch
    {
        >= 40 => "Very good to excellent rock mass (massive) - high charge demand",
        >= 10 => "Good rock mass - high charge demand",
        >= 4 => "Fair rock mass - typical charge demand",
        >= 1 => "Poor rock mass - typical charge demand",
        >= 0.1 => "Very poor rock mass - low charge demand, use short rounds",
        > 0 => "Extremely poor rock mass - low charge demand, short rounds and immediate support",
        _ => "Q not computed"
    };

    /// <summary>
    /// Suggested class from rock type, per the official DoED Nepal guideline:
    /// "Guidelines for Estimation of Explosive Quantity for Hydro Tunnel Construction", Table 6-5
    /// (blastability of Nepali rock types based on SPR, after Zare 2007).
    /// Good: phyllite, mica gneiss, mica schist, mudstone, shale, schist, slate, siltstone.
    /// Poor: amphibolite, (granitic/amphibolitic) gneiss, calcareous sandstone, limestone/dolomite,
    ///       quartzite, marble, magnetite, sandstone.
    /// </summary>
    public static SprBlastability SuggestFromRockType(RockType rockType) => rockType switch
    {
        RockType.Phyllite or RockType.Schist or RockType.Slate => SprBlastability.Good,
        RockType.Mixed or RockType.Other => SprBlastability.Medium,
        _ => SprBlastability.Poor // gneiss, quartzite, granite, amphibolite, limestone, dolomite
    };

    public static string ExplainSuggestion(RockType rockType) => SuggestFromRockType(rockType) switch
    {
        SprBlastability.Good => $"{rockType}: good blastability per DoED guideline Table 6-5 (low charge demand).",
        SprBlastability.Poor => $"{rockType}: poor blastability per DoED guideline Table 6-5 (high charge demand). Note: mica-rich gneiss may behave as good blastability.",
        _ => $"{rockType}: mixed/unknown lithology - medium charge demand assumed."
    };

    // ---- V4 rock-mass quality classes -----------------------------------------------------------

    /// <summary>
    /// Owner-approved V4 class boundaries. The six-class workflow normalizes the supplied
    /// five-class DoED table so exceptional ground is identified rather than hidden in Class V.
    /// </summary>
    public static int RockClassFromQ(double q) => q switch
    {
        > 40 => 1,
        >= 10 => 2,
        >= 1 => 3,
        >= 0.1 => 4,
        >= 0.01 => 5,
        > 0 => 6,
        _ => 0
    };

    /// <summary>V4 normalized RMR classes: I &gt;80, II 60-80, III 40-60, IV 20-40, V 10-20, VI &lt;10.</summary>
    public static int RockClassFromRmr(double rmr) => rmr switch
    {
        > 80 => 1,
        >= 60 => 2,
        >= 40 => 3,
        >= 20 => 4,
        >= 10 => 5,
        > 0 => 6,
        _ => 0
    };

    // RmrFromGsi / GsiToRmrCitation removed with S9 (b) (2026-08-24): GSI is retired as a
    // rock-mass-classification input. The class the engine consumes is resolved from Q or RMR
    // directly, so the GSI->RMR correlation added a hop and an uncertainty band (and was only
    // valid above GSI 25) without adding information.

    public static int ResolveRockClass(DesignInput input)
    {
        if (input.RockMassQualityClass is >= 1 and <= 6) return input.RockMassQualityClass;
        if (input.QValue > 0) return RockClassFromQ(input.QValue);
        if (input.RMR > 0) return RockClassFromRmr(input.RMR);
        return 0;
    }

    /// <summary>One logged input that implies a different charge demand than the governing one (ENG-28). Never overwrites.</summary>
    public sealed record ChargeDemandDisagreement(string Message, string Recommendation, bool IsRockTypeSuggestion);

    /// <summary>Result of <see cref="ResolveChargeDemand"/>: the single charge demand the design uses and why.</summary>
    public sealed record ChargeDemandResolution(int RockClass, SprBlastability Spr, string BasisText, List<ChargeDemandDisagreement> Disagreements);

    /// <summary>
    /// ENG-28: the one place that turns the geology input into the NTNU charge demand. The engineer's
    /// <see cref="DesignInput.RockMassQualityBasis"/> says which input governs; every other logged input is only
    /// checked against it and reported in <see cref="ChargeDemandResolution.Disagreements"/>, never used to overwrite it.
    /// The empty basis keeps the pre-ENG-28 rule (class, then Q, then RMR) for old project files.
    /// If the basis names an input that is missing, it falls back to that legacy rule (Validate rejects this case).
    /// </summary>
    public static ChargeDemandResolution ResolveChargeDemand(DesignInput input)
    {
        const string Source = "DoED Table 6-7 rock class";
        List<ChargeDemandDisagreement> notes = [];
        string basis = input.RockMassQualityBasis ?? "";
        int cls;
        SprBlastability spr;
        string text;
        string governing;
        bool legacy = false;

        if (basis == RockBasis.Blastability)
        {
            spr = input.SprClass;
            cls = input.RockMassQualityClass is >= 1 and <= 6 ? input.RockMassQualityClass
                : input.QValue > 0 ? RockClassFromQ(input.QValue)
                : input.RMR > 0 ? RockClassFromRmr(input.RMR) : 0;
            text = $"Charge demand = {spr}, from the blastability class chosen by the engineer";
            governing = "the blastability class you chose";
        }
        else if (basis == RockBasis.Direct && input.RockMassQualityClass is >= 1 and <= 6)
        {
            cls = input.RockMassQualityClass;
            spr = ChargeDemandFromRockClass(cls);
            text = $"Charge demand = {spr}, from the rock class you chose (class {Roman(cls)}, {Source} ranges)";
            governing = $"rock class {Roman(cls)}";
        }
        else if (basis == RockBasis.Q && input.QValue > 0)
        {
            cls = RockClassFromQ(input.QValue);
            spr = ChargeDemandFromRockClass(cls);
            text = $"Charge demand = {spr}, from Q = {input.QValue:0.###} (rock class {Roman(cls)}, DoED Table 6-7)";
            governing = $"Q = {input.QValue:0.###}";
        }
        else if (basis == RockBasis.Rmr && input.RMR > 0)
        {
            cls = RockClassFromRmr(input.RMR);
            spr = ChargeDemandFromRockClass(cls);
            text = $"Charge demand = {spr}, from RMR = {input.RMR:0.#} (rock class {Roman(cls)}, DoED Table 6-7)";
            governing = $"RMR = {input.RMR:0.#}";
        }
        else
        {
            legacy = true;
            cls = ResolveRockClass(input);
            if (cls > 0)
            {
                spr = ChargeDemandFromRockClass(cls);
                string via = input.RockMassQualityClass is >= 1 and <= 6 ? "the rock class" : input.QValue > 0 ? $"Q = {input.QValue:0.###}" : $"RMR = {input.RMR:0.#}";
                text = $"Charge demand = {spr}, from {via} (rock class {Roman(cls)}, DoED Table 6-7); no rock input basis chosen, order class, Q, RMR";
            }
            else
            {
                spr = input.SprClass;
                text = $"Charge demand = {spr}, from the blastability class entered (no rock class, Q or RMR)";
            }
            governing = $"rock class {Roman(cls)} (legacy order class, Q, RMR)";
        }

        if (legacy)
        {
            if (cls > 0 && input.SprClass != spr)
                notes.Add(new($"The entered blastability class {input.SprClass} was replaced by {spr}, resolved from {governing}.",
                    "Choose a rock input basis (Q, RMR, rock class or blastability class) so the design uses what you intend.", false));
            return new(cls, spr, text, notes);
        }

        void Check(string name, int impliedClass, string recommendation)
        {
            SprBlastability implied = ChargeDemandFromRockClass(impliedClass);
            if (implied != spr)
                notes.Add(new($"{name} implies charge demand {implied} (class {Roman(impliedClass)}), but the design uses {spr} from {governing}.", recommendation, false));
        }
        if (basis != RockBasis.Q && input.QValue > 0)
            Check($"Q = {input.QValue:0.###}", RockClassFromQ(input.QValue), "Review the logged Q, or set the rock input basis to Q if it is the better evidence.");
        if (basis != RockBasis.Rmr && input.RMR > 0)
            Check($"RMR = {input.RMR:0.#}", RockClassFromRmr(input.RMR), "Review the logged RMR, or set the rock input basis to RMR if it is the better evidence.");
        if (basis != RockBasis.Direct && input.RockMassQualityClass is >= 1 and <= 6)
            Check($"Rock class {Roman(input.RockMassQualityClass)}", input.RockMassQualityClass, "Review the chosen rock class, or set the rock input basis to rock class.");
        if (basis == RockBasis.Blastability)
        {
            SprBlastability suggested = SuggestFromRockType(input.RockType);
            if (suggested != spr)
                notes.Add(new($"Rock type {input.RockType} suggests charge demand {suggested} (DoED Table 6-5), but the design uses {spr} from {governing}.",
                    "Information only: the rock type is a rule of thumb; confirm the blastability class from the face.", true));
        }
        return new(cls, spr, text, notes);
    }

    private static string Roman(int cls) => cls switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", 6 => "VI", _ => "?" };

    /// <summary>True when the design has a rock input the engine can use: a rock class, Q or RMR, or a blastability class chosen directly (ENG-28).</summary>
    public static bool HasRockInput(DesignInput input) =>
        input.RockMassQualityBasis == RockBasis.Blastability || ResolveRockClass(input) is >= 1 and <= 6;

    /// <summary>DoED Table 6-9 has five rows; V4 Class VI deliberately uses the Class V row.</summary>
    public static int DoedPowderFactorClass(int rockClass) => rockClass == 6 ? 5 : Math.Clamp(rockClass, 0, 5);

    public static SprBlastability ChargeDemandFromRockClass(int rockClass) => rockClass switch
    {
        1 or 2 => SprBlastability.Poor,
        3 or 4 => SprBlastability.Medium,
        5 or 6 => SprBlastability.Good,
        _ => SprBlastability.Medium
    };

    public static string DescribeRockClass(int rockClass) => rockClass switch
    {
        1 => "Class I - Very Good Rock (Q > 40, RMR > 80)",
        2 => "Class II - Good Rock (Q 10-40, RMR 60-80)",
        3 => "Class III - Fair Rock (Q 1-10, RMR 40-60)",
        4 => "Class IV - Poor Rock (Q 0.1-1, RMR 20-40)",
        5 => "Class V - Very Poor Rock (Q 0.01-0.1, RMR 10-20)",
        6 => "Class VI - Exceptional Ground (Q < 0.01, RMR < 10)",
        _ => "Rock class not determined"
    };
}
