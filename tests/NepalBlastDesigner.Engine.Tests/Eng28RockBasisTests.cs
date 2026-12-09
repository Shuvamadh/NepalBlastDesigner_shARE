using System.Globalization;
using System.Text;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// ENG-28: the rock input basis the engineer chose is the one that sets the charge demand; nothing is
// overwritten out of sight, and every other logged input is only checked against it.
internal static class Eng28RockBasisTests
{
    private static DesignInput Ntnu() => TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.2, 6.5, 3.5);

    private static string Pattern(BlastDesign d)
    {
        StringBuilder sb = new();
        foreach (BlastHole h in d.Pattern.Holes)
            sb.Append(CultureInfo.InvariantCulture, $"{h.HoleId}|{h.Group}|{h.X:0.####}|{h.Y:0.####}|{h.Length:0.###}|{h.ChargeKg:0.####};");
        return sb.ToString();
    }

    private static string BasisText(BlastDesign d) =>
        d.MethodTrace.Single(t => t.Item == "Charge demand basis").Formula;

    public static void BlastabilityClassGivesThreeDifferentPatterns()
    {
        Dictionary<SprBlastability, BlastDesign> designs = [];
        foreach (SprBlastability spr in Enum.GetValues<SprBlastability>())
        {
            DesignInput input = Ntnu();
            input.EmptyHoleCount = 0; input.EmptyHoleDiameter = 102; input.Advance = 4.0; // auto relief count: the NTNU relief area differs Good 165 / Medium 217 / Poor 270 cm2 at 5 m
            input.RockMassQualityBasis = RockBasis.Blastability;
            input.SprClass = spr;
            designs[spr] = DesignEngine.Calculate(input);
            Check.That(BasisText(designs[spr]).Contains($"Charge demand = {spr}") && BasisText(designs[spr]).Contains("blastability class chosen by the engineer"),
                $"Blastability {spr}: trace must say so, got: {BasisText(designs[spr])}");
            Check.That(designs[spr].Input.SprClass == spr, $"Engine must use the {spr} class the engineer chose.");
        }
        Check.That(Pattern(designs[SprBlastability.Good]) != Pattern(designs[SprBlastability.Medium]), "Good and Medium must give different patterns.");
        Check.That(Pattern(designs[SprBlastability.Medium]) != Pattern(designs[SprBlastability.Poor]), "Medium and Poor must give different patterns.");
        Check.That(Pattern(designs[SprBlastability.Good]) != Pattern(designs[SprBlastability.Poor]), "Good and Poor must give different patterns.");
        // The V-cut engine takes the same route.
        DesignInput v1 = TestInputs.Shape(GeometryType.DShapeTunnel, 4.3, 4.0, 3.0, CutMethod.Wedge), v2 = v1.Clone();
        v1.RockMassQualityBasis = v2.RockMassQualityBasis = RockBasis.Blastability;
        v1.SprClass = SprBlastability.Good; v2.SprClass = SprBlastability.Poor;
        v1.QValue = v2.QValue = 0; v1.RMR = v2.RMR = 0; // no logged rock input at all: class 0 must be handled by every cross-check
        Check.That(Pattern(DesignEngine.Calculate(v1)) != Pattern(DesignEngine.Calculate(v2)), "V-cut must also follow the chosen blastability class.");
    }

    public static void DisagreeingRmrWarnsAndNeverOverwrites()
    {
        DesignInput good = Ntnu();
        good.RockMassQualityBasis = RockBasis.Blastability;
        good.SprClass = SprBlastability.Good;
        good.RMR = 85;
        BlastDesign d = DesignEngine.Calculate(good);
        Check.That(d.Input.SprClass == SprBlastability.Good && BasisText(d).StartsWith("Charge demand = Good"), "With basis Blastability the charge demand must stay Good whatever RMR says.");
        Check.That(d.Warnings.Any(w => w.Code == "W135" && w.Severity == WarningSeverity.Warning && w.Message.Contains("RMR = 85")), "W135 must name the disagreeing RMR.");
        DesignInput poor = good.Clone(); poor.SprClass = SprBlastability.Poor;
        Check.That(Pattern(d) != Pattern(DesignEngine.Calculate(poor)), "A Good choice must not be silently computed as Poor.");
    }

    public static void EachBasisIsTraced()
    {
        DesignInput q = Ntnu(); q.RockMassQualityBasis = RockBasis.Q; q.QValue = 15; q.RMR = 65;
        BlastDesign dq = DesignEngine.Calculate(q);
        Check.That(dq.Input.SprClass == SprBlastability.Poor && BasisText(dq).Contains("Poor") && BasisText(dq).Contains("Q = 15") && BasisText(dq).Contains("class II"), "Q 15: " + BasisText(dq));
        Check.That(!dq.Warnings.Any(w => w.Code == "W135"), "Q 15 with consistent RMR 65 must not warn.");

        DesignInput r = Ntnu(); r.RockMassQualityBasis = RockBasis.Rmr; r.RMR = 30; r.QValue = 0;
        BlastDesign dr = DesignEngine.Calculate(r);
        Check.That(dr.Input.SprClass == SprBlastability.Medium && BasisText(dr).Contains("RMR = 30") && BasisText(dr).Contains("class IV"), "RMR 30: " + BasisText(dr));

        DesignInput c = Ntnu(); c.RockMassQualityBasis = RockBasis.Direct; c.RockMassQualityClass = 5;
        BlastDesign dc = DesignEngine.Calculate(c);
        Check.That(dc.Input.SprClass == SprBlastability.Good && BasisText(dc).Contains("class V"), "Class 5: " + BasisText(dc));
        Check.That(dc.Warnings.Any(w => w.Code == "W135"), "Default Q 4 / RMR 55 (class III) disagree with a chosen class V and must be reported.");
    }

    public static void LegacyBasisIsUnchanged()
    {
        List<(string, DesignInput)> inputs = [("default", new DesignInput()), ("test input", Ntnu())];
        inputs.AddRange(NepalDesignTemplateCatalog.Templates.Select(t => ($"template {t.Id}", t.Build())));
        foreach ((string name, DesignInput original) in inputs)
        {
            DesignInput legacy = original.Clone();
            legacy.RockMassQualityBasis = RockBasis.Legacy;
            // The pre-ENG-28 rule: class, then Q, then RMR, charge demand from that class.
            DesignInput oldRule = legacy.Clone();
            oldRule.RockMassQualityBasis = legacy.RockMassQualityClass is >= 1 and <= 6 ? RockBasis.Direct : legacy.QValue > 0 ? RockBasis.Q : RockBasis.Rmr;
            BlastDesign a = DesignEngine.Calculate(legacy), b = DesignEngine.Calculate(oldRule);
            Check.That(Pattern(a) == Pattern(b), $"{name}: legacy basis must give the same pattern as the old rule.");
            Check.That(a.Input.SprClass == b.Input.SprClass, $"{name}: legacy charge demand must match the old rule.");
        }
        // An old file whose entered class was replaced says so instead of hiding it.
        DesignInput replaced = Ntnu(); replaced.SprClass = SprBlastability.Poor;
        BlastDesign d = DesignEngine.Calculate(replaced);
        Check.That(d.Input.SprClass == SprBlastability.Medium && d.Warnings.Any(w => w.Code == "W135" && w.Message.Contains("replaced")), "Legacy replacement must be flagged with W135.");
        Check.That(replaced.SprClass == SprBlastability.Poor, "The caller's input must not be written to.");
    }

    public static void ValidateNamesTheMissingInput()
    {
        DesignInput q = Ntnu(); q.RockMassQualityBasis = RockBasis.Q; q.QValue = 0;
        Check.That(DesignEngine.Validate(q).Errors.Any(e => e.Contains("basis is Q") && e.Contains("Q is not entered")), "Basis Q with Q = 0 must be rejected by name.");
        DesignInput r = Ntnu(); r.RockMassQualityBasis = RockBasis.Rmr; r.RMR = 0;
        Check.That(DesignEngine.Validate(r).Errors.Any(e => e.Contains("basis is RMR")), "Basis RMR with RMR = 0 must be rejected.");
        DesignInput c = Ntnu(); c.RockMassQualityBasis = RockBasis.Direct; c.RockMassQualityClass = 0;
        Check.That(DesignEngine.Validate(c).Errors.Any(e => e.Contains("basis is Direct")), "Basis Direct with no class must be rejected.");
        DesignInput foo = Ntnu(); foo.RockMassQualityBasis = "Foo";
        Check.That(DesignEngine.Validate(foo).Errors.Any(e => e.Contains("\"Foo\"")), "An unknown basis must be rejected.");
        DesignInput ok = Ntnu(); ok.RockMassQualityBasis = RockBasis.Blastability;
        Check.That(DesignEngine.Validate(ok).Errors.Count == 0, "Blastability basis needs nothing else.");
    }

    public static void FromQAgreesWithTheEngineMapping()
    {
        for (double q = 0.001; q < 2000; q *= 1.07)
            Check.That(BlastabilityMapper.FromQ(q) == BlastabilityMapper.ChargeDemandFromRockClass(BlastabilityMapper.RockClassFromQ(q)), $"FromQ({q}) must equal the engine mapping.");
        foreach (double q in new[] { 0.01, 0.1, 1, 10, 40, 41 })
            Check.That(BlastabilityMapper.FromQ(q) == BlastabilityMapper.ChargeDemandFromRockClass(BlastabilityMapper.RockClassFromQ(q)), $"FromQ({q}) boundary.");
    }
}
