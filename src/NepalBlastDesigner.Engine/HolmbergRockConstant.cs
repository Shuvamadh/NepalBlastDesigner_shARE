using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

/// <summary>
/// Rock constant resolver for the corrected Holmberg / Langefors tunnel method.
/// The resolver is deterministic and appends its basis to MethodTrace.
/// </summary>
internal static class HolmbergRockConstant
{
    internal const string LeeKimSource = "Lee, Jong, Kim, Choi & Jeon 2002 automated tunnel blasting program, Eq. (1), R=0.804 from 23 tunnel tests";
    private const string QToRmrSource = "Bieniawski-style Q-RMR correlation used for tunnel logging cross-checks";
    private static readonly string DefaultSource = $"{Branding.ShortName} rock-type default for Holmberg/Langefors c";

    internal static double Resolve(DesignInput input, List<DesignTraceEntry> trace)
    {
        double rmr;
        string formula;
        string source;

        if (input.RMR > 0)
        {
            rmr = input.RMR;
            formula = $"RMR entered = {input.RMR:0.#}; c = clamp(0.00573*RMR + 0.057, 0.2, 1.0)";
            source = LeeKimSource;
        }
        else if (input.QValue > 0)
        {
            rmr = 9.0 * Math.Log(input.QValue) + 44.0;
            formula = $"RMR ~= 9*ln(Q) + 44 = {rmr:0.#}; c = clamp(0.00573*RMR + 0.057, 0.2, 1.0)";
            source = $"{QToRmrSource}; {LeeKimSource}";
            trace.Add(new("Equivalent RMR from Q", Math.Round(rmr, 1), "-",
                "RMR ~= 9*ln(Q) + 44 when direct RMR is not entered", QToRmrSource));
        }
        else if (input.RockMassQualityClass is >= 1 and <= 6)
        {
            SprBlastability demand = BlastabilityMapper.ChargeDemandFromRockClass(input.RockMassQualityClass);
            double classC = demand switch
            {
                SprBlastability.Good => 0.30,
                SprBlastability.Poor => 0.50,
                _ => 0.40
            };
            trace.Add(new("Rock constant c", classC, "kg/m3",
                $"Engineer-selected Class {input.RockMassQualityClass} -> {demand} SPR charge demand -> c = {classC:0.00}; direct RMR/Q overrides this class fallback",
                $"DoED Nepal Table 6-7 rock classes; {DefaultSource}"));
            return classC;
        }
        else if (input.RockMassQualityBasis == RockBasis.Blastability)
        {
            // ENG-28: the engineer chose the blastability class directly and logged no Q, RMR or class,
            // so c follows the chosen charge demand through the same class table as above.
            double demandC = input.SprClass switch { SprBlastability.Good => 0.30, SprBlastability.Poor => 0.50, _ => 0.40 };
            trace.Add(new("Rock constant c", demandC, "kg/m3",
                $"Blastability class chosen by the engineer: {input.SprClass} SPR charge demand -> c = {demandC:0.00}; no RMR, Q or rock class entered",
                $"DoED Nepal Table 6-7 rock classes; {DefaultSource}"));
            return demandC;
        }
        else
        {
            double defaultC = DefaultRockConstant(input.RockType);
            trace.Add(new("Rock constant c", Math.Round(defaultC, 3), "kg/m3",
                $"Rock-type default for {input.RockType}; use RMR/Q logging to replace this fallback",
                DefaultSource));
            return defaultC;
        }

        double c = Math.Clamp(0.00573 * rmr + 0.057, 0.2, 1.0);
        trace.Add(new("Rock constant c", Math.Round(c, 3), "kg/m3", formula, source));
        // ENG-28: c follows RMR, or Q through RMR, even when another input governs the charge demand. Say so when they differ.
        int governing = BlastabilityMapper.ResolveChargeDemand(input).RockClass;
        int cClass = BlastabilityMapper.RockClassFromRmr(rmr);
        if (governing is >= 1 and <= 6 && Math.Abs(cClass - governing) > 1)
            trace.Add(new("Rock constant c basis differs from charge demand basis", Math.Abs(cClass - governing), "class steps",
                $"c comes from RMR {rmr:0.#} (rock class {cClass}) but the charge demand is governed by rock class {governing} ({BlastabilityMapper.ResolveChargeDemand(input).Spr}); set RMR to match the governing evidence to bring them together",
                "DoED Table 6-7 rock class ranges; " + LeeKimSource));
        return c;
    }

    private static double DefaultRockConstant(RockType rockType) => rockType switch
    {
        RockType.Phyllite or RockType.Schist or RockType.Slate => 0.30,
        RockType.Gneiss or RockType.Quartzite or RockType.Granite or RockType.Amphibolite => 0.50,
        RockType.Limestone or RockType.Dolomite => 0.45,
        RockType.Mixed => 0.40,
        _ => 0.40
    };
}
