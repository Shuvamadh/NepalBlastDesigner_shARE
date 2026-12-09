using System.Reflection;
using System.Text.RegularExpressions;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Engine.Geometry;

// INF-22: the warning-code registry (Core/WarningCodeCatalog.cs) is complete and every code is fired by a test.
// Scan test: src/ holds no code the catalog does not list. Retired test: no retired code is raised.
// Firing tests: one scenario per active code; each scenario's warnings must contain the code with a severity the
// entry allows, and every fired warning must follow the wording rules (ENGINEERING_STANDARDS 1.10).
internal static class Inf22WarningCatalogTests
{
    // Active codes no input or edit can reach (dead code). Keep this empty unless a code is truly unreachable.
    private static readonly Dictionary<string, string> Unreachable = new()
    {
    };

    private static readonly string[] RetiredCodes = ["W050", "W073", "W087", "W104", "W105"];

    public static string WarningCodesDocPath() => Path.Combine(VerifyMatrix.FindRepoRoot(), "docs", "WARNING_CODES.md");

    // The printed registry (user guide) must equal the registry. Fix: run the harness with --write-warning-codes-doc.
    public static void WarningCodesDocIsCurrent()
    {
        string path = WarningCodesDocPath();
        string expected = WarningCodeCatalog.ToMarkdown();
        string actual = File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n") : "";
        Check.That(actual == expected,
            "docs/WARNING_CODES.md is out of date with WarningCodeCatalog. Fix: dotnet tests/NepalBlastDesigner.Engine.Tests/bin/Release/net8.0/NepalBlastDesigner.Engine.Tests.dll --write-warning-codes-doc");
    }

    // ---------- 2a. scan ----------
    public static void CatalogIsCompleteAndWellFormed()
    {
        IReadOnlyList<WarningCodeEntry> all = WarningCodeCatalog.All;
        Check.That(all.Count > 0, "The catalog is empty.");
        List<string> dupes = [.. all.GroupBy(e => e.Code).Where(g => g.Count() > 1).Select(g => g.Key)];
        Check.That(dupes.Count == 0, $"Duplicate catalog codes: {string.Join(", ", dupes)}.");
        string? previous = null;
        HashSet<string> inputNames = [.. typeof(DesignInput).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name)];
        foreach (WarningCodeEntry e in all)
        {
            Check.That(Regex.IsMatch(e.Code, @"^W\d{3}$"), $"Catalog code '{e.Code}' does not match W + three digits.");
            Check.That(previous is null || string.CompareOrdinal(previous, e.Code) < 0, $"Catalog is not in code order at {e.Code}.");
            previous = e.Code;
            Check.That(string.CompareOrdinal(e.Code, WarningCodeCatalog.NextFreeCode) < 0, $"{e.Code} is not below NextFreeCode {WarningCodeCatalog.NextFreeCode}.");
            foreach (string name in e.FixInputs)
                Check.That(inputNames.Contains(name), $"{e.Code}: FixInputs name '{name}' is not a public property of DesignInput.");
            if (e.IsRetired)
            {
                Check.That(e.Retired!.Length > 10, $"{e.Code}: a retired entry needs its reason.");
                continue;
            }
            Check.That(!string.IsNullOrWhiteSpace(e.Meaning) && !string.IsNullOrWhiteSpace(e.Fix) && !string.IsNullOrWhiteSpace(e.Source),
                $"{e.Code}: an active entry needs Meaning, Fix and Source.");
            Check.That(e.AlsoRaisedAs != e.Severity, $"{e.Code}: AlsoRaisedAs repeats Severity.");
        }
        foreach (string retired in RetiredCodes)
            Check.That(WarningCodeCatalog.Find(retired)?.IsRetired == true, $"{retired} must be registered as retired.");

        string root = RepoRoot();
        List<string> missing = [];
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            if (Path.GetFileName(file) == "WarningCodeCatalog.cs") continue; // the registry itself (its NextFreeCode names a code that is not raised)
            foreach (Match m in Regex.Matches(File.ReadAllText(file), "\"(W\\d{3})\""))
                if (WarningCodeCatalog.Find(m.Groups[1].Value) is null) missing.Add($"{m.Groups[1].Value} in {Path.GetRelativePath(root, file)}");
        }
        Check.That(missing.Count == 0, $"Warning codes in src/ that are not in the catalog: {string.Join("; ", missing.Distinct())}.");
        Check.That(WarningCodeCatalog.FixPhase(new DesignWarning("W013", WarningSeverity.Warning, "x", "y")) == WarningPhase.Timing, "FixPhase lookup failed.");
    }

    // ---------- 2b. retired ----------
    public static void RetiredCodesAreNeverRaised()
    {
        string root = RepoRoot();
        List<string> raised = [];
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains("WarningCodeCatalog.cs") || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
            string text = File.ReadAllText(file);
            foreach (string code in RetiredCodes)
                if (Regex.IsMatch(text, $"\"{code}\"")) raised.Add($"{code} in {Path.GetRelativePath(root, file)}");
        }
        Check.That(raised.Count == 0, $"Retired codes still appear as string literals in src/: {string.Join("; ", raised)}.");
    }

    // ---------- 2c. firing ----------
    private static readonly HashSet<string> Fired = [];

    private static DesignInput Base() => TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);
    private static DesignInput Small(CutMethod cut) => TestInputs.Compact(cut);

    /// <summary>Calculates a design, lets <paramref name="edit"/> change its input, and runs the warning analysis on it.</summary>
    private static List<DesignWarning> Analyse(Action<DesignInput> edit, DesignInput? from = null)
    {
        BlastDesign d = DesignEngine.Calculate(from ?? Base());
        edit(d.Input);
        return WarningsEngine.Analyse(d);
    }

    /// <summary>Calculates a design, edits its holes by hand and recalculates the totals and warnings (UI-21 path).</summary>
    private static List<DesignWarning> EditHoles(Action<List<BlastHole>, DesignInput> edit)
    {
        BlastDesign d = DesignEngine.Calculate(Base());
        edit(d.Pattern.Holes, d.Input);
        return DesignTotals.Recalculate(d).Warnings;
    }

    // ENG-42 same-size relief cut base case (as SmallReliefCutTests.Nepal(5, 5, 2.5)).
    private static DesignInput SameSize() => new()
    {
        GeometryType = GeometryType.DShapeTunnel, Width = 5.0, Height = 5.0, Advance = 2.5,
        HoleDiameter = 45, EmptyHoleDiameter = 45, EmptyHoleCount = 0,
        ExplosiveSnapshot = new ExplosiveProduct { Density = 1150, CartridgeDiameter = 32, RWS = 80, VOD = 4500 },
        SprClass = SprBlastability.Medium, CutMethod = CutMethod.SmallReliefParallel, BlastDesignMethod = BlastDesignMethod.NTNU,
        DrillingEquipment = DrillingEquipment.BoomJumbo, LookoutAngle = 3, MaxChargePerDelay = 20, RockType = RockType.Gneiss, UCS = 80
    };

    private static List<DesignWarning> Calc(Action<DesignInput> edit, DesignInput? from = null)
    {
        DesignInput input = from ?? Base();
        edit(input);
        return DesignEngine.Calculate(input).Warnings;
    }

    private static void Run(params (string Code, Func<List<DesignWarning>> Scenario)[] scenarios)
    {
        List<string> problems = [];
        foreach ((string code, Func<List<DesignWarning>> scenario) in scenarios)
        {
            try
            {
                List<DesignWarning> warnings = scenario();
                WarningCodeEntry? entry = WarningCodeCatalog.Find(code);
                if (entry is null || entry.IsRetired) { problems.Add($"{code}: not an active catalog code."); continue; }
                foreach (DesignWarning w in warnings) CheckWording(w, problems);
                List<DesignWarning> hits = [.. warnings.Where(w => w.Code == code)];
                if (hits.Count == 0) { problems.Add($"{code}: not raised (raised: {string.Join(", ", warnings.Select(w => w.Code).Distinct())})."); continue; }
                foreach (DesignWarning w in hits)
                    if (!entry.Allows(w.Severity)) problems.Add($"{code}: raised as {w.Severity}, the catalog allows {entry.Severity}/{entry.AlsoRaisedAs}.");
                Fired.Add(code);
            }
            catch (Exception ex)
            {
                problems.Add($"{code}: scenario threw {ex.GetType().Name}: {ex.Message}");
            }
        }
        Check.That(problems.Count == 0, string.Join(" | ", problems.Distinct()));
    }

    private static void CheckWording(DesignWarning w, List<string> problems)
    {
        foreach ((string label, string text) in new[] { ("Message", w.Message), ("Recommendation", w.Recommendation) })
        {
            string where = $"{w.Code} {label} '{text}'";
            if (string.IsNullOrWhiteSpace(text)) { problems.Add($"{w.Code} {label} is empty."); continue; }
            if (!(char.IsUpper(text[0]) || char.IsDigit(text[0]))) problems.Add($"{where} does not start with an uppercase letter or digit.");
            if (!text.EndsWith('.')) problems.Add($"{where} does not end with a full stop.");
            if (text.Contains('!')) problems.Add($"{where} contains '!'.");
            if (text.Contains("  ")) problems.Add($"{where} contains a double space.");
        }
    }

    public static void FiringProfileRockAndGeneral()
    {
        Run(
            ("W001", () => Analyse(i => i.ExplosiveSnapshot.CartridgeDiameter = 42)),
            ("W002", () => Analyse(i => i.EmptyHoleDiameter = 64)),
            ("W003", () => Analyse(i => { i.Groundwater = GroundwaterCondition.Flowing; i.ExplosiveSnapshot.WaterResistance = WaterResistance.Poor; })),
            ("W004", () => Analyse(i => i.Advance = i.MaxPracticalDepth * 0.95)),
            ("W005", () => Analyse(i => i.DrillingAccuracyPercent = 7)),
            ("W006", () => Analyse(i => i.SqueezingRisk = true)),
            ("W007", () => Analyse(i => i.MaxChargePerDelay = 0.1)),
            ("W008", () => Analyse(i => i.ExplosiveSnapshot.VerificationStatus = VerificationStatus.TemplateUnverified)),
            ("W011", () => Analyse(i => i.IsFoliated = true)),
            ("W012", () => Analyse(i => { i.DetonatorSystem = DetonatorSystem.Electric; i.Groundwater = GroundwaterCondition.Flowing; })),
            ("W013", () => Calc(i => { i.PpvLimit = 2; i.VibrationDistance = 20; i.PpvSiteConstantK = 1000; i.PpvAttenuationAlpha = 1.5; })),
            ("W142", () => Analyse(i => { i.PpvLimit = 5; i.VibrationDistance = 0; })),
            // The used cut is Burn; a method that only supports other cuts raises W014, a requested cut that differs raises W019.
            ("W014", () => Analyse(i => i.BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom)),
            ("W019", () => Analyse(i => i.CutMethod = CutMethod.Wedge)),
            ("W070", () => Analyse(i => i.Width = -1)),
            ("W057", () => DrillingLengthLimiter.Evaluate(Cap(i => i.Advance = i.MaxPracticalDepth + 1), GeometryCalculator.Compute(Base()), CutMethod.BurnParallel).Warnings),
            ("W103", () => Calc(i => { i.QValue = 0.5; i.RMR = 0; })),
            ("W113", () => Calc(i => { i.QValue = 0.05; i.RMR = 70; })),
            ("W116", () => Calc(i => { i.RockMassQualityClass = 6; i.QValue = 0; i.RMR = 0; i.SprClass = SprBlastability.Medium; })));
    }

    private static DesignInput Cap(Action<DesignInput> edit)
    {
        DesignInput i = Base();
        edit(i);
        return i;
    }

    public static void FiringGeology()
    {
        DesignInput foliated = Base();
        foliated.IsFoliated = true;
        DesignInput nothing = Base();
        (nothing.UCS, nothing.RMR, nothing.QValue, nothing.RQD, nothing.JointSpacing) = (0, 0, 0, 0, 0);
        // The orientation codes depend on the dip direction against the tunnel axis, so scan a coarse grid of orientations.
        List<DesignWarning> grid = [];
        foreach (double da in new[] { 30.0, 60.0, 85.0 })
        {
            for (double dd = 0; dd < 360; dd += 30)
            {
                DesignInput i = Base();
                (i.IsFoliated, i.DominantDipDirectionDeg, i.DominantDipAngleDeg, i.JointSpacing) = (true, dd, da, 0.2);
                grid.AddRange(DesignEngine.Calculate(i).Warnings);
            }
        }
        List<DesignWarning> Orientation() => grid;
        Run(
            ("W040", () => GeologyNormalizer.Normalize(foliated).Warnings),
            ("W041", () => GeologyNormalizer.Normalize(Cap(i => { i.IsFoliated = true; i.DominantDipDirectionDeg = 400; i.DominantDipAngleDeg = 45; })).Warnings),
            ("W042", Orientation), ("W043", Orientation), ("W044", Orientation),
            ("W045", () => GeologyNormalizer.Normalize(nothing).Warnings),
            ("W046", () => GeologyNormalizer.Normalize(Cap(i => i.MajorLithologicalContacts = 2)).Warnings),
            ("W047", Orientation), ("W048", Orientation), ("W049", Orientation));
    }

    public static void FiringCutAndPatternInputs()
    {
        DesignInput wide = Small(CutMethod.Wedge);
        wide.BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom;
        wide.VCutStyle = VCutStyle.WideApex;
        DesignInput wedgeRound = Small(CutMethod.Wedge);
        wedgeRound.BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom;
        wedgeRound.VCutStyle = VCutStyle.WideApex;
        wedgeRound.Advance = 1.8;
        DesignInput wedgeLong = wide.Clone();
        wedgeLong.Advance = 3.5;
        List<DesignWarning> ApexOut()
        {
            BlastDesign d = DesignEngine.Calculate(wide);
            // The built apex of a wide V is in range; a built apex outside the range is placed on the trace as the engine would record it.
            d.MethodTrace.RemoveAll(t => t.Item == "V-cut apex angle (outermost pair)");
            d.MethodTrace.Add(new("V-cut apex angle (outermost pair)", 30, "deg", "test fixture", "test fixture"));
            return WarningsEngine.Analyse(d);
        }
        DesignInput vang = Small(CutMethod.Wedge);
        vang.BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom;
        vang.VCutAngleAxisDeg = 40;
        vang.VCutStyle = VCutStyle.WideApex;
        vang.MaxPracticalDepth = 6.0;
        DesignInput pyramid2 = vang.Clone();
        DesignInput shortWedge = wedgeRound.Clone();
        shortWedge.Advance = 0.5;
        // W119 as Warning (rock bridge below the deviation) and as Error (holes intersect at the collar).
        List<DesignWarning> W119() => [.. Calc(i => { i.AngularDeviationMPerM = 0.08; i.CollaringErrorM = 0.1; i.MaxPracticalDepth = 6.0; }),
            .. Calc(i => { i.CollaringErrorM = 0.05; i.HoleDiameter = 45; i.AngularDeviationMPerM = 0.12; i.EmptyHoleDiameter = 200; i.MaxPracticalDepth = 6.0; })];
        Run(
            ("W009", () => EditHoles((h, _) => h.RemoveRange(3, h.Count - 3))),
            ("W017", () => Analyse(i => i.Advance = 3.5, wide)),
            ("W018", ApexOut),
            ("W051", () => DrillingLengthLimiter.Evaluate(Cap(i => i.EmptyHoleDiameter = 64), GeometryCalculator.Compute(Base()), CutMethod.BurnParallel).Warnings),
            ("W052", () => DrillingLengthLimiter.Evaluate(vang, GeometryCalculator.Compute(vang), CutMethod.Wedge).Warnings),
            ("W053", () => DrillingLengthLimiter.Evaluate(vang, GeometryCalculator.Compute(vang), CutMethod.Wedge).Warnings),
            ("W054", () => DrillingLengthLimiter.Evaluate(pyramid2, GeometryCalculator.Compute(pyramid2), CutMethod.Pyramid).Warnings),
            ("W055", () => LookoutAngleCalculator.Evaluate(new DesignInput { LookoutAngle = 0, OverbreakAllowance = 0.2 }, 3.0).Warnings),
            // W056 as Warning (angle above 4 deg) and as Info (3 deg, excess under 0.10 m).
            ("W056", () => [.. LookoutAngleCalculator.Evaluate(new DesignInput { LookoutAngle = 5, OverbreakAllowance = 0.1 }, 3.0).Warnings,
                            .. LookoutAngleCalculator.Evaluate(new DesignInput { LookoutAngle = 3, OverbreakAllowance = 0.1 }, 3.0).Warnings]),
            ("W141", () => LookoutAngleCalculator.Evaluate(new DesignInput { LookoutAngle = 6, OverbreakAllowance = 0.5 }, 3.0).Warnings),
            ("W102", () => Calc(_ => { }, wedgeRound)),
            ("W111", () => Calc(i => i.Advance = 5.0, Cap(i => i.MaxPracticalDepth = 6.15))),
            ("W112", () => Calc(_ => { }, wedgeLong)),
            ("W114", () => Calc(i => { i.EmptyHoleCount = 1; i.EmptyHoleDiameter = 76; i.Advance = 3.5; i.MaxPracticalDepth = 6.0; })),
            ("W121", () => Calc(_ => { }, shortWedge)),
            ("W131", () => Calc(i => i.EmptyHoleDiameter = 0)),
            ("W132", () => Calc(i => { i.EmptyHoleDiameter = 64; i.EmptyHoleCount = 2; })),
            ("W133", () => Calc(i => { i.EmptyHoleDiameter = 102; i.EmptyHoleCount = 6; })),
            ("W134", () => Calc(i => { i.EmptyHoleDiameter = 40; i.EmptyHoleCount = 1; })),
            ("W135", () => Calc(i => { i.RockMassQualityBasis = RockBasis.Blastability; i.SprClass = SprBlastability.Good; i.RMR = 25; })),
            ("W136", () => Calc(i => { i.RockMassQualityBasis = RockBasis.Blastability; i.SprClass = BlastabilityMapper.SuggestFromRockType(i.RockType) == SprBlastability.Good ? SprBlastability.Poor : SprBlastability.Good; })),
            ("W137", () => Calc(i => { i.EmptyHoleCount = 1; i.CollaringErrorM = 0.1; i.AngularDeviationMPerM = 0.05; }, SameSize())),
            ("W138", () => Calc(i => { i.EmptyHoleCount = 1; i.ExplosiveSnapshot = new ExplosiveProduct { Density = 1000, CartridgeDiameter = 17, RWS = 60, VOD = 3500 }; }, SameSize())),
            // ENG-16 part 2: a 38 mm hole is below the 45-64 mm NTNU tables.
            ("W139", () => Calc(i => i.HoleDiameter = 38)),
            // ENG-22: a water-tunnel contour quality lowers the necessary number by 5 % and takes the default round more than 10 % above it (the incremental cut has fewer holes than the old quadrangle cut, so the plain default round no longer deviates).
            ("W140", () => Calc(i => i.ContourQuality = ContourQualityClass.WaterTunnel)),
            ("W143", () => Calc(i => i.ExplosiveSnapshot = new ExplosiveProduct { Density = 1200, CartridgeDiameter = 38, RWS = 100, VOD = 5000 }, SameSize())),
            ("W144", () => Calc(i => i.ExplosiveSnapshot = new ExplosiveProduct { Density = 1200, CartridgeDiameter = 38, RWS = 100, VOD = 5000 }, SameSize())),
            ("W119", W119),
            // A large collaring error leaves only four charged cut holes on a 35 m2 face.
            ("W120", () => Calc(i => { i.CollaringErrorM = 0.2; i.HoleDiameter = 45; i.AngularDeviationMPerM = 0; i.EmptyHoleDiameter = 102; i.MaxPracticalDepth = 6.0; })),
            ("W130", () =>
            {
                BlastDesign d = DesignEngine.Calculate(TestInputs.Shape(GeometryType.HorseshoeTunnel, 6.4, 4.8, 3.0, CutMethod.BurnParallel));
                foreach (BlastHole h in d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut && (h.Remarks.Contains("incremental cut stage 1 ") || h.Remarks.Contains("incremental cut stage 2 ")))) { h.X *= 6; h.Y *= 6; }
                d.Warnings.RemoveAll(w => w.Code == "W130");
                d.MethodTrace.RemoveAll(t => t.Item.StartsWith("Cut expansion"));
                CutExpansionCheck.Apply(d);
                return d.Warnings;
            }));
    }

    public static void FiringHoleEdits()
    {
        Run(
            ("W010", () => EditHoles((h, _) => h.ForEach(x => { x.ChargeKg *= 8; x.BottomChargeKg *= 8; x.ColumnChargeKg *= 8; }))),
            ("W117", () => EditHoles((h, _) => h.ForEach(x => { x.ChargeKg *= 0.05; x.BottomChargeKg *= 0.05; x.ColumnChargeKg *= 0.05; }))),
            ("W071", () => EditHoles((h, _) => h.Clear())),
            ("W072", () => EditHoles((h, _) => h.First(x => x.Group == HoleGroupType.Stoping).X = 100)),
            ("W074", () => EditHoles((h, _) => h.RemoveAll(x => x.Group == HoleGroupType.Contour))),
            ("W075", () => EditHoles((h, i) => h.RemoveAll(x => x.Group == HoleGroupType.Contour && x.Y > 1.0))),
            ("W076", () => EditHoles((h, i) => h.RemoveAll(x => x.Group == HoleGroupType.Contour && (x.Y < 1.3 || x.Remarks.Contains("wall", StringComparison.OrdinalIgnoreCase))))),
            ("W077", () => EditHoles((h, _) => { List<BlastHole> keep = [.. h.Where(x => x.Group == HoleGroupType.Contour).Take(2)]; h.RemoveAll(x => x.Group == HoleGroupType.Contour && !keep.Contains(x)); })),
            ("W078", () => EditHoles((h, _) => h.RemoveAll(x => x.Group == HoleGroupType.Lifter))),
            ("W079", () => EditHoles((h, _) =>
            {
                BlastHole top = h.Where(x => x.Group == HoleGroupType.Contour).OrderByDescending(x => x.Y).First();
                BlastHole lifter = h.First(x => x.Group == HoleGroupType.Lifter);
                (lifter.X, lifter.Y) = (top.X, top.Y);
            })),
            ("W080", () => EditHoles((h, _) => h.Where(x => x.Group == HoleGroupType.Cut).ToList().ForEach(x => x.DelayNumber = 99))),
            ("W081", () => EditHoles((h, _) => h.Where(x => x.Group == HoleGroupType.Contour).ToList().ForEach(x => x.DelayNumber = 1))),
            ("W082", () => EditHoles((h, _) => h.Where(x => x.Group == HoleGroupType.Lifter).ToList().ForEach(x => x.DelayNumber = 1))),
            ("W083", () => EditHoles((h, _) => h.First(x => x.Group == HoleGroupType.Contour && x.ChargeKg > 0).ChargeCombinationId = "")),
            ("W084", () => EditHoles((h, _) => h.First(x => x.Group == HoleGroupType.Contour && x.ChargeKg > 0).DelayNumber = 0)),
            ("W085", () => EditHoles((h, _) => h.First(x => x.IsEmpty).ChargeKg = 0.5)),
            ("W086", () => EditHoles((h, _) => h.First(x => x.Group == HoleGroupType.Contour && x.ChargeKg > 0).ChargeKg = 0)),
            ("W088", () => EditHoles(MoveStopingHoleToBoundary)),
            ("W089", () => EditHoles((h, _) =>
            {
                List<BlastHole> s = [.. h.Where(x => x.Group == HoleGroupType.Stoping && !x.IsEmpty).Take(2)];
                (s[1].X, s[1].Y) = (s[0].X + 0.02, s[0].Y);
            })),
            ("W090", () => EditHoles((h, _) =>
            {
                List<BlastHole> e = [.. h.Where(x => x.IsEmpty).Take(2)];
                (e[1].X, e[1].Y) = (e[0].X + 0.04, e[0].Y);
            })),
            ("W091", () => EditHoles((h, i) =>
            {
                i.MaxChargePerDelay = 1;
                foreach (BlastHole x in h.Where(x => !x.IsEmpty && x.ChargeKg > 0)) { x.DelayNumber = 1; x.DelayTimeMs = 100; }
            })),
            ("W122", () => EditHoles((_, _) => { })));
    }

    private static void MoveStopingHoleToBoundary(List<BlastHole> holes, DesignInput input)
    {
        BlastHole s = holes.First(x => x.Group == HoleGroupType.Stoping);
        ProfilePoint b = TunnelSectionCatalog.NearestBoundaryPoint(TunnelSectionCatalog.Build(input), s.X, s.Y);
        double dx = s.X - b.X, dy = s.Y - b.Y, len = Math.Sqrt(dx * dx + dy * dy);
        s.X = b.X + dx / len * 0.03;
        s.Y = b.Y + dy / len * 0.03;
    }

    public static void FiringChargingTimingAndChecks()
    {
        DesignInput heavy = Base();
        heavy.StopingChargeMultiplier = 3; heavy.CutChargeMultiplier = 3; heavy.ContourChargeMultiplier = 3; heavy.LifterChargeMultiplier = 3;
        DesignInput fines = Base();
        (fines.CutChargeMultiplier, fines.StopingChargeMultiplier, fines.ContourChargeMultiplier, fines.LifterChargeMultiplier) = (5, 5, 5, 5); // 5 = ENG-40 hard limit
        (fines.UCS, fines.QValue, fines.RMR, fines.JointSpacing, fines.DrillingAccuracyPercent) = (10, 0.1, 20, 0.05, 20);
        DesignInput classI = Small(CutMethod.BurnParallel);
        classI.RockMassQualityClass = 1; classI.QValue = 0; classI.RMR = 0; classI.SprClass = SprBlastability.Good;
        DesignInput rig = TestInputs.Outcome(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 8.0, 7.5, 3.0);
        DrillRigCatalog.ApplyTo(DrillRigCatalog.Find("epiroc-boomer-s1")!, rig);
        DesignInput stock = Small(CutMethod.BurnParallel);
        stock.UseSiteDelayStock = true;
        stock.MsDetonatorSeriesId = DetonatorSeriesCatalog.NonelMsId;
        stock.LpDetonatorSeriesId = DetonatorSeriesCatalog.NonelLpId;
        stock.SiteStockMsNumbers = "1-6";
        stock.SiteStockLpNumbers = "2, 4, 6";
        DesignInput starved = stock.Clone();
        starved.SiteStockLpNumbers = "2";
        DesignInput tight = Small(CutMethod.BurnParallel);
        tight.UseSiteDelayStock = true;
        tight.MsDetonatorSeriesId = DetonatorSeriesCatalog.NonelMsId;
        tight.LpDetonatorSeriesId = DetonatorSeriesCatalog.NonelLpId;
        tight.SiteStockMsNumbers = "1,2,3,4,5,6,7,8,9,10";
        tight.SiteStockLpNumbers = "1,2";
        Run(
            ("W106", () => Calc(_ => { }, heavy)),
            ("W107", () => Calc(i => i.MuckingOversizeLimitM = 0.01)),
            ("W108", () => Calc(i => i.DamageCriticalPpvMms = 5)),
            ("W109", () => Calc(i => i.MaxChargePerDelay = 1)),
            ("W110", () => Calc(_ => { }, fines)),
            ("W115", () => Calc(_ => { }, classI)),
            ("W118", () => Analyse(i => i.ExplosiveSnapshot.CartridgeDiameter = 25)),
            ("W123", () => Calc(_ => { }, rig)),
            ("W124", () => Calc(_ => { }, starved)),
            ("W125", () => Calc(_ => { }, tight)),
            ("W126", () => Calc(_ => { }, stock)));
    }

    // Every active code is either fired by a test above or listed as unreachable with a reason.
    public static void EveryActiveCodeHasAFiringTest()
    {
        Fired.Clear();
        FiringProfileRockAndGeneral();
        FiringGeology();
        FiringCutAndPatternInputs();
        FiringHoleEdits();
        FiringChargingTimingAndChecks();
        List<string> untested = [.. WarningCodeCatalog.All.Where(e => !e.IsRetired && !Fired.Contains(e.Code) && !Unreachable.ContainsKey(e.Code)).Select(e => e.Code)];
        Check.That(untested.Count == 0, $"Active codes with no firing test: {string.Join(", ", untested)}.");
        foreach (string code in Unreachable.Keys)
            Check.That(!Fired.Contains(code), $"{code} is listed as unreachable but a test fires it; remove it from the list.");
    }

    // ---------- 2d. sweep ----------
    public static void SweepRaisesOnlyRegisteredCodesWithAllowedSeverity()
    {
        List<(string Name, DesignInput Input)> inputs = [.. NepalDesignTemplateCatalog.Templates.Select(t => (t.Name, t.Build()))];
        inputs.Add(("default", new DesignInput()));
        DesignInput ntnu = new() { BlastDesignMethod = BlastDesignMethod.NTNU, CutMethod = CutMethod.BurnParallel };
        DesignInput wedge = new() { BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom, CutMethod = CutMethod.Wedge };
        inputs.Add(("NTNU default", ntnu));
        inputs.Add(("Wedge default", wedge));
        Check.That(inputs.Count == 9, $"Expected 6 templates + 3 default rounds, got {inputs.Count}.");
        List<string> problems = [];
        foreach ((string name, DesignInput input) in inputs)
        {
            BlastDesign d = DesignEngine.Calculate(input);
            foreach (DesignWarning w in d.Warnings)
            {
                WarningCodeEntry? e = WarningCodeCatalog.Find(w.Code);
                if (e is null) problems.Add($"{name}: {w.Code} is not registered.");
                else if (e.IsRetired) problems.Add($"{name}: retired {w.Code} was raised.");
                else if (!e.Allows(w.Severity)) problems.Add($"{name}: {w.Code} raised as {w.Severity}.");
                CheckWording(w, problems);
            }
        }
        Check.That(problems.Count == 0, string.Join(" | ", problems.Distinct()));
    }

    private static string RepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "NepalBlastDesigner.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("NepalBlastDesigner.sln not found above the test binaries.");
    }
}
