using System.Globalization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Engine.Geometry;

/// <summary>
/// FABLE5 W7: Blast Pattern Verification System matrix runner. Spec: BLAST_PATTERN_VERIFICATION_SYSTEM.md.
/// Drives the independent oracle (verification/expected_oracle.csv, produced by verification/oracle.py,
/// which has zero reference to this engine's own algorithms) through DesignEngine.Calculate for all 96
/// scenarios, evaluates the check battery (A geometric invariants, B method conformance, C charging/energy,
/// D initiation, E prediction sanity, F reference anchors, G regression), and writes a scorecard.
///
/// Honesty note (read before trusting any single row): several geometric checks (A4, A5) are implemented
/// as disclosed APPROXIMATIONS, not the literal geometric algorithm the spec names (true largest-empty-
/// circle via Delaunay, true arc-length ordering) - true computational-geometry implementations were out
/// of scope for landing the harness end-to-end in one pass. Every approximated check says so in its own
/// Detail text. This runner never fixes engine code - it reports what the engine currently produces against
/// the oracle, for Fable 5 to adjudicate per the spec's own "Work assignments" section.
/// </summary>
internal static class VerifyMatrix
{
    // Independent oracle: NTNU 2A-05 sec. 3.33 pull, 90 % at 48 mm and 96 % at 64 mm, linear between, clamped outside.
    private static double NtnuPullFactorOracle(double dMm) => Math.Clamp(0.90 + 0.06 * (dMm - 48.0) / 16.0, 0.90, 0.96);

    private sealed record OracleRow(
        string Shape, double W, double H, double Area, int RockClass, string Spr, string Cut,
        double Advance, double L, double Kbl,
        double BContour, double SContour, double BLifter, double SLifter,
        double BRowNear, double SRowNear, double BStoping, double SStoping,
        double ReliefAreaReqCm2, double ScTargetDoed, double ScTargetPrimary, string ScPrimarySource, double ScBandLo, double ScBandHi, double ScNtnuCheck,
        int HolesEst, int HolesLo, int HolesHi,
        double? CutQLeeEq3, double? CutQFauske, double? VCutPlaneBurden, string VCutApexDeg, string KblValidity)
    {
        // VAL-7: invariant culture, so ids match the baseline keys on a de-DE machine too.
        public string Id => string.Create(CultureInfo.InvariantCulture, $"{Shape}_{W:0.0}x{H:0.0}_ClassX{RockClass}_{Cut}");
        public bool Parallel => Cut.Equals("parallel", StringComparison.OrdinalIgnoreCase);
    }

    internal sealed record CheckResult(string ScenarioId, string Category, string CheckId, string Status, string Detail);

    private static readonly (string Name, double? Area, int? Class, string? Cut, int Holes, double Sc)[] Refs =
    [
        ("FR-01-I", 45.2, 1, "vcut", 100, 1.25), ("FR-01-II", 45.2, 2, "vcut", 98, 1.23),
        ("FR-01-III", 46.2, 3, "vcut", 102, 1.17), ("FR-01-IV", 45.6, 4, "vcut", 111, 1.08),
        ("DoED-Fig6-12", 29.85, null, null, 150, 2.78), ("FR-07-gallery", 22.54, 3, null, 69, 1.92),
        ("Lee-burn-45", null, 2, "parallel", 108, 1.13), ("Lee-V-58", null, 3, "vcut", 120, 0.82),
        // 2026-09-25 owner project designs: FR-06 parallel cut (project sheet: 19.5 m2,
        // 3 m round, 50 holes, 143.25 kg, SC 1.66, "poor blastability" - class not stated) and        // FR-02 V-cut (contractor drawing table: 23.171 m2, 76 holes, 1.58 kg/m3, rock type II-III).
        ("FR-06", 19.5, null, "parallel", 50, 1.66), ("FR-02", 23.171, 3, "vcut", 76, 1.58),
        // FR-03 Explosive Plan (Dec 2022) Table 1, HRT V-cut: 7.29 m2, 40 holes,
        // 1.5 m holes, 30.4 kg/round. SC 2.93 = 30.4/(7.29 x 0.95 x 1.5); the plan itself states 4 kg/m3.
        ("FR-03-plan", 7.29, null, "vcut", 40, 2.93)
    ];

    public static int Run(string[] args)
    {
        bool approveBaseline = args.Any(a => a.Equals("--approve-baseline", StringComparison.OrdinalIgnoreCase));
        bool allowKnownFails = args.Any(a => a.Equals("--allow-known-fails", StringComparison.OrdinalIgnoreCase));
        bool writeFailSet = args.Any(a => a.Equals("--write-fail-set", StringComparison.OrdinalIgnoreCase));
        string? filter = ArgValue(args, "--filter");
        bool filterGiven = args.Any(a => a.Equals("--filter", StringComparison.OrdinalIgnoreCase));
        if (filterGiven && filter is null)
        {
            Console.Error.WriteLine("verify-matrix: --filter needs a value (a substring of a scenario id).");
            return 2;
        }

        // VAL-7: refusals come first, before the oracle is read and before any file is touched.
        if (approveBaseline && ApproveBaselineRefusal(args) is { } refusal)
        {
            Console.Error.WriteLine("verify-matrix: --approve-baseline refused: " + refusal);
            return 2;
        }
        if (writeFailSet && filter is not null)
        {
            Console.Error.WriteLine("verify-matrix: --write-fail-set refused: it writes the whole set of FAILs, which a --filter run does not have.");
            return 2;
        }

        string repoRoot = FindRepoRoot();
        string oraclePath = Path.Combine(repoRoot, "verification", "expected_oracle.csv");
        if (!File.Exists(oraclePath))
        {
            Console.Error.WriteLine($"verify-matrix: oracle CSV not found at {oraclePath}. Run `python verification/oracle.py` (or `py verification/oracle.py`) first.");
            return 1;
        }

        List<OracleRow> rows = ParseOracle(oraclePath);
        if (filter is not null)
        {
            rows = [.. rows.Where(r => r.Id.Contains(filter, StringComparison.OrdinalIgnoreCase))];
            if (rows.Count == 0 && !"Stress".Contains(filter, StringComparison.OrdinalIgnoreCase) && !filter.Contains("Stress", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine($"verify-matrix: --filter \"{filter}\" matches no scenario.");
                return 2;
            }
        }

        string resultsDir = ResultsDir(args, repoRoot);
        string svgDir = Path.Combine(resultsDir, "svg");
        Directory.CreateDirectory(svgDir);

        string baselinePath = Path.Combine(repoRoot, "verification", "baselines", "latest.csv");
        Dictionary<string, (int Holes, double Sc)> baseline = File.Exists(baselinePath) ? LoadBaseline(baselinePath) : [];

        List<CheckResult> all = [];
        Dictionary<string, (int Holes, double Sc)> currentRun = [];

        foreach (OracleRow r in rows)
        {
            DesignInput input = BuildInput(r);
            BlastDesign design;
            try
            {
                design = DesignEngine.Calculate(input);
            }
            catch (Exception ex)
            {
                all.Add(new CheckResult(r.Id, "RUN", "CALC", "FAIL", $"DesignEngine.Calculate threw: {ex.Message}"));
                continue;
            }

            currentRun[r.Id] = (design.TotalHoles, design.SpecificCharge);
            all.AddRange(Evaluate(r, design, input));
            if (baseline.TryGetValue(r.Id, out (int Holes, double Sc) prior))
            {
                all.Add(RegressionCheck(r.Id, prior, (design.TotalHoles, design.SpecificCharge)));
            }
            else
            {
                all.Add(new CheckResult(r.Id, "G", BaselineDriftCheckId, "N/A", "no baseline row for this scenario yet"));
            }

            WriteSvg(Path.Combine(svgDir, r.Id + ".svg"), design);
        }

        if (filter is null || "Stress".Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            filter.Contains("Stress", StringComparison.OrdinalIgnoreCase))
        {
            all.AddRange(VerifyMatrixStress.Run());
        }

        WriteMatrixCsv(Path.Combine(resultsDir, "matrix_results.csv"), all);
        WriteScorecard(Path.Combine(resultsDir, "SCORECARD.md"), all, rows.Count);

        int failCount = all.Count(c => c.Status == "FAIL");
        int warnCount = all.Count(c => c.Status == "WARN");

        // DEF-9/INF-11: --allow-known-fails lets a release proceed past FAILs the engineer-of-
        // record has actually written down as accepted in DEFECT_LEDGER.md's Acceptance log
        // (DEVELOPMENT_LIFECYCLE.md sec. 9 - written rationale, named owner, dated), not a
        // blanket "skip the matrix" escape hatch. Acceptance is scoped to an exact count per
        // check ID: if today's FAIL count for that check exceeds what was accepted, the excess
        // still blocks - this only ever lets through the specific residual that was signed off,
        // never silently absorbs a new regression that happens to land on the same check ID.
        // VAL-7: the ledger is read for --approve-baseline too (an approval needs every FAIL accepted).
        Dictionary<string, int> accepted = allowKnownFails || approveBaseline ? LoadAcceptedFailCounts(repoRoot) : [];
        Dictionary<string, int> failsByCheck = all.Where(c => c.Status == "FAIL")
            .GroupBy(c => c.CheckId)
            .ToDictionary(g => g.Key, g => g.Count());

        if (approveBaseline)
        {
            // Refused before the baseline file is touched. (The results CSV, scorecard and SVGs above are
            // ordinary regenerated output.)
            int unaccepted = FailsBlockingApproval(failsByCheck, accepted);
            if (unaccepted > 0)
            {
                Console.Error.WriteLine($"verify-matrix: --approve-baseline refused: {unaccepted} FAIL(s) are not covered by an ACCEPT line in DEFECT_LEDGER.md. " +
                    "A baseline is approved only from a run whose every FAIL other than the baseline drift (G1) is accepted. The baseline was not touched.");
                return 2;
            }

            string reason = ArgValue(args, "--reason")!;
            Directory.CreateDirectory(Path.GetDirectoryName(baselinePath)!);
            WriteBaseline(baselinePath, currentRun);
            int drift = failsByCheck.GetValueOrDefault(BaselineDriftCheckId, 0);
            AppendApproval(Path.Combine(Path.GetDirectoryName(baselinePath)!, "APPROVALS.md"), reason, currentRun.Count, drift);
            Console.WriteLine($"verify-matrix: baseline approved and written to {baselinePath} ({currentRun.Count} scenarios, {drift} of them had drifted). " +
                "Reason recorded in verification/baselines/APPROVALS.md; baselines are never auto-approved. " +
                "The scorecard still shows the run before the approval: run --verify-matrix again.");
            return 0;
        }

        Console.WriteLine($"verify-matrix: {rows.Count} scenarios, {all.Count} checks - {all.Count(c => c.Status == "PASS")} PASS, " +
            $"{warnCount} WARN, {failCount} FAIL, {all.Count(c => c.Status == "N/A")} N/A. See {resultsDir}\\SCORECARD.md");

        // VAL-7: per-scenario reference (optional). A FAIL outside it is NEW and always exits 1;
        // a pair in it that no longer fails is FIXED. Absent file: only the count rule below applies.
        string failSetPath = Path.Combine(repoRoot, "verification", "baselines", "fail_set_reference.csv");
        List<(string Check, string Scenario)> currentFails = [.. all.Where(c => c.Status == "FAIL").Select(c => (c.CheckId, c.ScenarioId)).Distinct()];
        int newFails = 0;
        if (File.Exists(failSetPath))
        {
            (List<(string Check, string Scenario)> newPairs, List<(string Check, string Scenario)> fixedPairs) =
                CompareFailSet(LoadFailSet(failSetPath), currentFails, [.. all.Select(c => (c.CheckId, c.ScenarioId))]);
            foreach ((string check, string scenario) in newPairs) Console.WriteLine($"verify-matrix: NEW FAIL {check} in {scenario} (not in fail_set_reference.csv).");
            foreach ((string check, string scenario) in fixedPairs) Console.WriteLine($"verify-matrix: FIXED {check} in {scenario} (in fail_set_reference.csv, no longer FAIL).");
            newFails = newPairs.Count;
        }

        if (writeFailSet)
        {
            // With --out the file goes to that folder, so a trial run never touches verification/baselines.
            string target = ArgValue(args, "--out") is null ? failSetPath : Path.Combine(resultsDir, "fail_set_reference.csv");
            WriteFailSet(target, currentFails);
            Console.WriteLine($"verify-matrix: wrote {currentFails.Count} (check_id, scenario_id) FAIL pair(s) to {target}.");
        }

        // VAL-7: stale acceptances are reported, never gating.
        foreach (string line in StaleAcceptanceLines(accepted, failsByCheck)) Console.WriteLine(line);

        if (failCount == 0) return 0;
        if (!allowKnownFails) return 1;

        int blocking = 0;
        foreach ((string checkId, int count) in failsByCheck)
        {
            int acceptedCount = accepted.GetValueOrDefault(checkId, 0);
            int overage = Math.Max(0, count - acceptedCount);
            blocking += overage;
            if (acceptedCount > 0)
            {
                Console.WriteLine(overage == 0
                    ? $"verify-matrix: {checkId} {count} FAIL fully covered by DEFECT_LEDGER.md acceptance (accepted {acceptedCount})."
                    : $"verify-matrix: {checkId} {count} FAIL exceeds DEFECT_LEDGER.md acceptance (accepted {acceptedCount}) by {overage} - still blocking.");
            }
        }
        if (newFails > 0)
        {
            Console.WriteLine($"verify-matrix: --allow-known-fails - {newFails} NEW FAIL(s) outside fail_set_reference.csv. Blocking.");
            return 1;
        }
        if (blocking == 0)
        {
            Console.WriteLine($"verify-matrix: --allow-known-fails - all {failCount} FAIL(s) are covered by accepted findings in DEFECT_LEDGER.md. Proceeding.");
            return 0;
        }
        Console.WriteLine($"verify-matrix: --allow-known-fails - {blocking} FAIL(s) are not covered by any accepted finding. Blocking.");
        return 1;
    }

    /// <summary>Value after <paramref name="name"/>, or null when the flag is absent or has no value.</summary>
    internal static string? ArgValue(string[] args, string name)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                return args[i + 1].StartsWith("--", StringComparison.Ordinal) ? null : args[i + 1];
        }
        return null;
    }

    /// <summary>The results folder: <c>--out &lt;dir&gt;</c> if given, else verification/results/current.</summary>
    internal static string ResultsDir(string[] args, string repoRoot) =>
        ArgValue(args, "--out") is { } o ? Path.GetFullPath(o) : Path.Combine(repoRoot, "verification", "results", "current");

    /// <summary>Why <c>--approve-baseline</c> must be refused for these arguments (exit 2), or null.
    /// Needs no file and no run; the "unaccepted FAIL" refusal is made later, once the run is known.</summary>
    internal static string? ApproveBaselineRefusal(string[] args)
    {
        if (args.Any(a => a.Equals("--filter", StringComparison.OrdinalIgnoreCase)))
            return "a --filter run covers only part of the scenarios, and an approval rewrites the whole baseline.";
        string? reason = ArgValue(args, "--reason");
        if (string.IsNullOrWhiteSpace(reason))
            return "give the reason: --approve-baseline --reason \"<why the baseline moves>\".";
        return null;
    }

    /// <summary>The check an approval exists to clear: today's run against the approved baseline.</summary>
    internal const string BaselineDriftCheckId = "G1";

    /// <summary>FAILs that stop an approval: every check beyond its accepted count, except the baseline drift
    /// itself. VAL-9: counting the drift made every approval of an intended change impossible.</summary>
    internal static int FailsBlockingApproval(Dictionary<string, int> failsByCheck, Dictionary<string, int> accepted) =>
        failsByCheck.Where(kv => kv.Key != BaselineDriftCheckId).Sum(kv => Math.Max(0, kv.Value - accepted.GetValueOrDefault(kv.Key, 0)));

    private static void AppendApproval(string path, string reason, int scenarios, int drift)
    {
        string oneLine = string.Join(' ', reason.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
        string entry = $"- {DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} ({scenarios} scenarios, {drift} drifted): {oneLine}";
        if (!File.Exists(path))
            File.WriteAllText(path, "# Baseline approvals\n\nOne line per `--verify-matrix --approve-baseline --reason \"...\"`, newest last.\n\n");
        File.AppendAllText(path, entry + "\n");
    }

    internal static List<(string Check, string Scenario)> LoadFailSet(string path)
    {
        List<(string, string)> set = [];
        foreach (string line in File.ReadLines(path).Skip(1))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            string[] c = SplitCsvLine(line);
            if (c.Length >= 2) set.Add((c[0], c[1]));
        }
        return set;
    }

    private static void WriteFailSet(string path, List<(string Check, string Scenario)> pairs)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using StreamWriter w = new(path, append: false);
        w.WriteLine("check_id,scenario_id");
        foreach ((string check, string scenario) in pairs.OrderBy(p => p.Check, StringComparer.Ordinal).ThenBy(p => p.Scenario, StringComparer.Ordinal))
            w.WriteLine($"{Csv(check)},{Csv(scenario)}");
    }

    /// <summary>NEW = FAIL now but not in the reference. FIXED = in the reference, was evaluated this run, and no longer FAILs.</summary>
    internal static (List<(string Check, string Scenario)> New, List<(string Check, string Scenario)> Fixed) CompareFailSet(
        IEnumerable<(string Check, string Scenario)> reference,
        IEnumerable<(string Check, string Scenario)> currentFails,
        IEnumerable<(string Check, string Scenario)> evaluated)
    {
        HashSet<(string Check, string Scenario)> refSet = [.. reference];
        HashSet<(string Check, string Scenario)> failSet = [.. currentFails];
        HashSet<(string Check, string Scenario)> evalSet = [.. evaluated];
        return ([.. failSet.Where(p => !refSet.Contains(p)).OrderBy(p => p.Check, StringComparer.Ordinal).ThenBy(p => p.Scenario, StringComparer.Ordinal)],
                [.. refSet.Where(p => evalSet.Contains(p) && !failSet.Contains(p)).OrderBy(p => p.Check, StringComparer.Ordinal).ThenBy(p => p.Scenario, StringComparer.Ordinal)]);
    }

    /// <summary>One line per ACCEPT whose count is larger than the FAILs that now exist for that check.</summary>
    internal static List<string> StaleAcceptanceLines(Dictionary<string, int> accepted, Dictionary<string, int> failsByCheck) =>
        [.. accepted.OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Where(kv => kv.Value > failsByCheck.GetValueOrDefault(kv.Key, 0))
            .Select(kv => $"verify-matrix: STALE ACCEPT {kv.Key}: count={kv.Value} but only {failsByCheck.GetValueOrDefault(kv.Key, 0)} FAIL(s) now - lower or remove the line in DEFECT_LEDGER.md (not gating).")];

    /// <summary>Scenario ids of the oracle, built the way a run builds them (for the culture test).</summary>
    internal static List<string> OracleScenarioIds(string repoRoot) =>
        [.. ParseOracle(Path.Combine(repoRoot, "verification", "expected_oracle.csv")).Select(r => r.Id)];

    internal static HashSet<string> BaselineScenarioIds(string repoRoot) =>
        [.. LoadBaseline(Path.Combine(repoRoot, "verification", "baselines", "latest.csv")).Keys];

    /// <summary>Parses DEFECT_LEDGER.md's "## Acceptance log" section for lines of the form
    /// "- ACCEPT &lt;CheckId&gt;: count=&lt;N&gt;, ..." - see that section's own format note.
    /// Any line not matching this shape is ignored (the section is otherwise free-form prose).</summary>
    private static Dictionary<string, int> LoadAcceptedFailCounts(string repoRoot)
    {
        string ledgerPath = Path.Combine(repoRoot, "DEFECT_LEDGER.md");
        Dictionary<string, int> accepted = [];
        if (!File.Exists(ledgerPath)) return accepted;

        bool inAcceptanceSection = false;
        foreach (string rawLine in File.ReadAllLines(ledgerPath))
        {
            string line = rawLine.Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                inAcceptanceSection = line.Equals("## Acceptance log", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inAcceptanceSection) continue;

            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(
                line, @"^-\s*ACCEPT\s+([A-Za-z0-9]+)\s*:\s*count\s*=\s*(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (m.Success)
            {
                accepted[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
            }
        }
        return accepted;
    }

    internal static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "NepalBlastDesigner.sln"))) return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not locate repo root (NepalBlastDesigner.sln not found above " + AppContext.BaseDirectory + ").");
    }

    private static DesignInput BuildInput(OracleRow r) => new()
    {
        ProjectName = "VerifyMatrix", TunnelName = "VerifyMatrix", Chainage = "CH 0+000",
        GeometryType = GeometryType.HorseshoeTunnel,
        Width = r.W, Height = r.H,
        ArchRadius = r.W / 2.0,
        SidewallHeight = Math.Max(0.3, r.H - r.W / 2.0),
        Advance = r.Advance,
        HoleDiameter = 45,
        EmptyHoleDiameter = 102,
        EmptyHoleCount = 0,
        RockMassQualityClass = r.RockClass,
        SprClass = BlastabilityMapper.ChargeDemandFromRockClass(r.RockClass),
        RMR = 0,
        QValue = 0,
        ExplosiveSnapshot = new ExplosiveProduct { Density = 1150, CartridgeDiameter = 32, RWS = 80, VOD = 4500 },
        CutMethod = r.Parallel ? CutMethod.BurnParallel : CutMethod.Wedge,
        BlastDesignMethod = r.Parallel ? BlastDesignMethod.NTNU : BlastDesignMethod.LangeforsKihlstrom,
        DrillingEquipment = r.Parallel ? DrillingEquipment.BoomJumbo : DrillingEquipment.Jackhammer,
        LookoutAngle = 3,
        MaxPracticalDepth = 6.0,
        MaxChargePerDelay = 20,
        RockType = RockType.Gneiss
    };

    // ---------------------------------------------------------------------------------------
    // Check battery
    // ---------------------------------------------------------------------------------------

    private static List<CheckResult> Evaluate(OracleRow r, BlastDesign d, DesignInput input)
    {
        List<CheckResult> results = [];
        void Add(string cat, string id, string status, string detail) => results.Add(new CheckResult(r.Id, cat, id, status, detail));
        void AddShadow(string cat, string id, ShadowChecks.Decision dec) => results.Add(ShadowChecks.ToResult(r.Id, cat, id, dec));

        List<BlastHole> holes = d.Pattern.Holes;
        double dMeters = input.HoleDiameter / 1000.0;

        // ---- A. Geometric invariants (FAIL) ----
        bool a1 = !d.Warnings.Any(w => w.Code == "W072");
        Add("A", "A1", a1 ? "PASS" : "FAIL", a1 ? "no W072 containment warnings" : "containment warning present");

        List<BlastHole> charged = [.. holes.Where(h => !h.IsEmpty)];
        double sumX = charged.Sum(h => h.X);
        bool a2 = Math.Abs(sumX) < 0.15;
        Add("A", "A2", a2 ? "PASS" : "FAIL", $"sum(x) over charged holes = {sumX:F3} m (limit 0.15)");

        double minReq = Math.Max(0.30, 8 * dMeters);
        // S9 (c) fix (2026-08-23): Cut<->Cut used to be folded into the same blanket "cut
        // cluster" exemption as Cut<->Empty (relief), so A3 could never fail on undrillable
        // cut-quadrangle collisions (48/48 parallel scenarios had a Cut<->Cut pair below minReq,
        // 20/48 below 0.10 m). Only Cut<->Empty is exempted now - relief holes are deliberately
        // close to charged cut holes by design (NTNU Table 1, ~1.5-2.0x relief-hole diameter; A6
        // already treats this as fine up to 1.7x dg). Cut<->Cut is evaluated against its own
        // physically-derived drillability floor (hole diameter + 2x collaring error) instead of
        // the wider production-zone minReq, since a burn cut is deliberately the densest zone on
        // the face. The previous blanket same-group skip (Contour<->Contour, Lifter<->Lifter,
        // Stoping<->Stoping) is also removed - those pairs were never checked by A3 before.
        // Empty<->Empty (relief-hole cluster) pairs are exempt too - uncharged relief holes are
        // deliberately packed to a separate, tighter pitch (NtnuBurdenSpacingCatalog's
        // EmptyHoleDistanceMultiplier, clamped 0.12-0.30 m) and were never A3's job; that
        // spacing has its own dedicated check (DesignEngine's W090 / minEmptySpacing).
        double cutClusterFloor = dMeters + 2 * input.CollaringErrorM;
        double minDist = double.MaxValue;
        BlastHole? minA = null, minB = null;
        double minCutDist = double.MaxValue;
        BlastHole? minCutA = null, minCutB = null;
        for (int i = 0; i < holes.Count; i++)
        for (int j = i + 1; j < holes.Count; j++)
        {
            bool cutEmptyPair = (holes[i].Group == HoleGroupType.Cut && holes[j].IsEmpty) || (holes[j].Group == HoleGroupType.Cut && holes[i].IsEmpty);
            bool bothEmpty = holes[i].IsEmpty && holes[j].IsEmpty;
            if (cutEmptyPair || bothEmpty) continue;
            bool bothCut = holes[i].Group == HoleGroupType.Cut && holes[j].Group == HoleGroupType.Cut;
            double dist = Dist(holes[i], holes[j]);
            if (bothCut)
            {
                if (dist < minCutDist) { minCutDist = dist; minCutA = holes[i]; minCutB = holes[j]; }
            }
            else
            {
                if (dist < minDist) { minDist = dist; minA = holes[i]; minB = holes[j]; }
            }
        }
        // Collars are contractually stored to 0.001 m. A distance reconstructed from two rounded
        // coordinates can be up to about 0.0014 m below its unrounded design clearance, so use a
        // 2 mm comparison tolerance rather than reporting "0.360 < 0.360" as a false failure.
        bool a3Production = holes.Count < 2 || minDist == double.MaxValue || minDist >= minReq - 0.002;
        bool a3Cut = minCutDist == double.MaxValue || minCutDist >= cutClusterFloor - 0.002;
        bool a3 = a3Production && a3Cut;
        string a3Pair = minA is not null && minB is not null ? $" [{minA.HoleId}:{minA.Group} <-> {minB.HoleId}:{minB.Group}]" : "";
        string a3CutPair = minCutA is not null && minCutB is not null ? $" [{minCutA.HoleId} <-> {minCutB.HoleId}]" : "";
        Add("A", "A3", a3 ? "PASS" : "FAIL",
            $"min production collar spacing = {(minDist == double.MaxValue ? 0 : minDist):F3} m (limit {minReq:F3}){a3Pair}; " +
            $"min cut-cut collar spacing = {(minCutDist == double.MaxValue ? 0 : minCutDist):F3} m (drillability floor {cutClusterFloor:F3}){a3CutPair}");

        PatternQualityReport quality = PatternQualityAnalyzer.Analyze(d);
        bool a4 = quality.InteriorCoverageSampleCount == 0 || quality.InteriorCoverageRatio <= 1.25;
        Add("A", "A4", a4 ? "PASS" : "FAIL",
            $"sampled largest interior empty-circle radius = {quality.MaxInteriorCoverageGapM:F3} m; " +
            $"ratio = {quality.InteriorCoverageRatio:F3} (limit 1.25*max(B,S) = {quality.InteriorCoverageLimitM:F3} m)");

        // A5: APPROXIMATED contour arc gap via angular ordering + straight-line chord distance
        // (not true arc length along the section profile), plus a single-row lifter check.
        //
        // Confirmed by hand (dumping hole coordinates for Horseshoe_3.2x3.0_ClassX1_parallel):
        // a horseshoe/arch contour ring does NOT close at the bottom - the invert is covered by
        // the Lifter row instead, so the two lowest (springline) contour holes on the left and
        // right walls are genuinely ~2x their X-offset apart with no contour hole between them.
        // That is by design, not a coverage gap. Angle-ordering the contour holes and taking every
        // consecutive gap therefore always finds exactly one large "gap" (the open bottom) even on
        // a perfectly-formed ring - so the single largest gap is excluded here, and the SECOND-
        // largest consecutive gap is what actually catches a real missing-hole defect within the
        // ring itself. (If contour.Count is 2, there is only one pair and no ring to speak of;
        // treated as OK - too few holes to judge ring continuity from this check alone.)
        List<BlastHole> contour = [.. holes.Where(h => h.Group == HoleGroupType.Contour).OrderBy(h => Math.Atan2(h.Y, h.X))];
        List<double> gaps = [];
        for (int i = 1; i < contour.Count; i++) gaps.Add(Dist(contour[i - 1], contour[i]));
        gaps.Sort();
        double maxGap = gaps.Count <= 1 ? 0 : gaps[^2]; // second-largest: excludes the expected open-bottom gap
        double openInvertChord = gaps.Count == 0 ? 0 : gaps[^1]; // the excluded largest gap, reported so it stays visible
        bool contourGapOk = contour.Count < 3 || maxGap <= 1.25 * r.SContour;
        List<BlastHole> lifters = [.. holes.Where(h => h.Group == HoleGroupType.Lifter)];
        bool lifterRowOk = lifters.Count < 2 || (lifters.Max(h => h.Y) - lifters.Min(h => h.Y)) < 0.15;

        // S9 item (d) (2026-08-25): BPVS section 3 has always claimed A5 checks "corner lifters
        // present"; it never did. Two sub-checks now do, both FAIL like the rest of A5:
        //   (i)  occupancy - exactly one hole lies within 0.5*S_lifter of each invert corner and
        //        it is a Lifter. Catches a lifter row that fails to reach the corner, a corner
        //        owned by some other zone, and two collars crowded onto the corner.
        //   (ii) corner clearance - the nearest Contour hole to each corner lifter is at least
        //        max(0.75 S_contour, max(0.30 m, 8d)) away (ENG-46, 2026-12-12; was S_lifter): the
        //        threshold both engines apply when they drop a wall-contour terminus at the corner -
        //        and at most 1.5 S_contour away (ENG-46 wall foot: the engines fill a longer gap, so
        //        the smooth-blasting spacing reaches the corner).
        // (ii) is what makes this sub-check capable of failing at all. (i) alone cannot fail on
        // any current scenario - the pre-fix 3.2x3.0 offender sat ~0.45 m from the corner POINT
        // against a 0.32 m radius, even though it was only 0.364 m from the corner LIFTER - so
        // shipping (i) on its own would be another un-failable check (the N6/N7 finding this
        // project already has on its books). Confirm failability by reverting the engine guard
        // and watching the small faces go red before trusting a green run here.
        // S_lifter is the ORACLE's value, never the engine's; the -0.05 m slack on (ii) is B1's
        // own +/-5% oracle-vs-applied tolerance expressed in metres.
        var section = TunnelSectionCatalog.Build(input);
        double secMinY = section.SampledBoundary.Min(p => p.Y);
        double secMaxY = section.SampledBoundary.Max(p => p.Y);
        // Same invert band PatternLayoutUtil.BoundaryZone uses (lowest 14% of section height), so
        // the corner is located by the engine's own zone convention, not a new constant. The
        // corner is evaluated at the lifter collar elevation (invert + 0.12 m) because corner
        // crowding is a collar-plane question, not a 3-D wall/floor intersection question.
        var invertBand = section.SampledBoundary.Where(p => p.Y <= secMinY + 0.14 * (secMaxY - secMinY)).ToList();
        double cornerY = secMinY + 0.12;
        double cornerRadius = 0.5 * r.SLifter;
        double cornerClearance = Math.Max(0.75 * r.SContour, minReq);
        double wallFootLimit = 1.5 * r.SContour;
        List<string> cornerNotes = [];
        bool cornerOccupancyOk = true;
        bool cornerClearanceOk = true;
        if (lifters.Count >= 2 && invertBand.Count > 0)
        {
            foreach (double cornerX in new[] { invertBand.Min(p => p.X), invertBand.Max(p => p.X) })
            {
                List<BlastHole> near = [.. holes.Where(h =>
                    Math.Sqrt((h.X - cornerX) * (h.X - cornerX) + (h.Y - cornerY) * (h.Y - cornerY)) <= cornerRadius)];
                if (near.Count != 1 || near[0].Group != HoleGroupType.Lifter)
                {
                    cornerOccupancyOk = false;
                    cornerNotes.Add($"corner ({cornerX:F2},{cornerY:F2}) has {near.Count} hole(s) within {cornerRadius:F3} m " +
                        $"[{(near.Count == 0 ? "none" : string.Join("+", near.Select(h => $"{h.HoleId}:{h.Group}")))}], want exactly 1 Lifter");
                }

                BlastHole cornerLifter = lifters.OrderBy(h => Math.Abs(h.X - cornerX)).First();
                BlastHole? nearestContour = contour.OrderBy(h => Dist(h, cornerLifter)).FirstOrDefault();
                if (nearestContour is null) continue;
                double cornerGap = Dist(nearestContour, cornerLifter);
                if (cornerGap < cornerClearance - 0.05)
                {
                    cornerClearanceOk = false;
                    cornerNotes.Add($"{cornerLifter.HoleId}<->{nearestContour.HoleId} = {cornerGap:F3} m (corner clearance {cornerClearance:F3})");
                }
                else if (cornerGap > wallFootLimit + 0.05)
                {
                    cornerClearanceOk = false;
                    cornerNotes.Add($"{cornerLifter.HoleId}<->{nearestContour.HoleId} = {cornerGap:F3} m (wall-foot limit {wallFootLimit:F3})");
                }
            }
        }

        bool a5 = contourGapOk && lifterRowOk && cornerOccupancyOk && cornerClearanceOk;
        Add("A", "A5", a5 ? "PASS" : "FAIL",
            $"[approximated: chord distance, not arc length] max contour gap = {maxGap:F3} m (limit {1.25 * r.SContour:F3}); " +
            $"open-invert chord = {openInvertChord:F3} m (excluded from the limit by design - reported so the corner-terminus trade-off stays visible); " +
            $"lifter row spread = {(lifters.Count < 2 ? 0 : lifters.Max(h => h.Y) - lifters.Min(h => h.Y)):F3} m (limit 0.15); " +
            $"invert corners: {(lifters.Count < 2 || invertBand.Count == 0 ? "not evaluable (no lifter row)" : cornerOccupancyOk && cornerClearanceOk ? $"exactly 1 Lifter within {cornerRadius:F2} m of each, nearest Contour {cornerClearance:F2}-{wallFootLimit:F2} m" : string.Join("; ", cornerNotes))}");

        if (r.Parallel)
        {
            List<BlastHole> cut = [.. holes.Where(h => h.Group == HoleGroupType.Cut)];
            List<BlastHole> empty = [.. holes.Where(h => h.IsEmpty)];
            bool envelopeOk = cut.Count == 0 || (cut.Max(h => h.X) - cut.Min(h => h.X) <= 2.4 + 1e-6 && cut.Max(h => h.Y) - cut.Min(h => h.Y) <= 2.4 + 1e-6);
            const double dg = 0.102;
            bool reliefOk = empty.Count == 0 || cut.Count == 0 || empty.All(e => cut.Min(c => Dist(e, c)) <= 1.7 * dg + 0.05);
            bool a6 = envelopeOk && reliefOk;
            Add("A", "A6", a6 ? "PASS" : "FAIL", $"cut envelope {(cut.Count == 0 ? 0 : Math.Max(cut.Max(h => h.X) - cut.Min(h => h.X), cut.Max(h => h.Y) - cut.Min(h => h.Y))):F2} m (limit 2.4); relief-to-cut distance OK={reliefOk}");
        }
        else
        {
            Add("A", "A6", "N/A", "parallel-cut-only check");
        }

        if (!r.Parallel)
        {
            DesignTraceEntry? apexTrace = d.MethodTrace.FirstOrDefault(t =>
                t.Item.Equals("V-cut apex angle (outermost pair)", StringComparison.OrdinalIgnoreCase));
            // ENG-1 (2026-09-25, owner-approved): faces < 25 m2 use the near-parallel field V drawn in
            // the owner's Nepali designs - pair angle 4-24 deg (holes 78-88 deg to face), full requested
            // round. Larger faces keep the textbook wide V: apex 60-90 deg, advance <= W/2.
            // Re-derived here from face area, not read from the engine's own style flag.
            bool field = d.FaceArea < 25.0;
            (double lo, double hi) = field ? (4.0, 24.0) : (60.0, 90.0);
            double advLimit = field ? r.Advance : 0.5 * r.W;
            bool apexOk = apexTrace is not null && apexTrace.Value >= lo && apexTrace.Value <= hi;
            bool advOk = d.Input.Advance <= advLimit + 0.02;
            bool a7 = apexOk && advOk;
            Add("A", "A7", a7 ? "PASS" : "FAIL", $"{(field ? "field V" : "wide V")}: apex={(apexTrace?.Value.ToString("F1") ?? "n/a")} deg (want {lo:0}-{hi:0}); advance={d.Input.Advance:F2} m (limit {advLimit:F2})");
        }
        else
        {
            Add("A", "A7", "N/A", "V-cut-only check");
        }

        bool a8 = quality.MaxProductionRingOffsetErrorM <= 0.10 + 1e-6 &&
                  (quality.MinProductionRingGapRatio <= 0 || quality.MinProductionRingGapRatio >= 0.85 - 1e-6) &&
                  quality.MaxProductionRingGapRatio <= 1.15 + 1e-6;
        Add("A", "A8", a8 ? "PASS" : "FAIL",
            $"ring offset error={quality.MaxProductionRingOffsetErrorM:F3} m (limit 0.10); " +
            $"ring-gap range={quality.MinProductionRingGapRatio:F3}-{quality.MaxProductionRingGapRatio:F3} B (limit 0.85-1.15)");

        bool a9 = quality.RowNearestContourCoverageRatio >= 0.90 - 1e-6;
        Add("A", "A9", a9 ? "PASS" : "FAIL",
            $"row-nearest contour ring non-invert coverage={quality.RowNearestContourCoverageRatio:P0} (minimum 90%)");

        // ENG-26: cut validity guards (parallel cut only), read from the engine's own trace entries.
        if (r.Parallel)
        {
            foreach (CheckResult c in CutValidityChecks(r.Id, d, input)) results.Add(c);
        }
        else
        {
            Add("A", "A11", "N/A", "parallel-cut-only check");
            Add("A", "A12", "N/A", "parallel-cut-only check");
        }

        // ---- B. Method conformance vs oracle (FAIL beyond tolerance) ----
        (string Zone, double OracleB, double OracleS, string? BTrace, string? STrace)[] zones = r.Parallel
            ?
            [
                ("Contour", r.BContour, r.SContour, "Contour burden B", "Contour spacing S"),
                ("Lifter", r.BLifter, r.SLifter, "Lifter burden B", "Lifter spacing S"),
                ("RowNear", r.BRowNear, r.SRowNear, "Row-nearest-contour burden B", "Row-nearest-contour spacing S"),
                ("Stoping", r.BStoping, r.SStoping, "Stoping burden B", "Stoping spacing S"),
            ]
            :
            [
                ("Contour", r.BContour, r.SContour, null, "Contour spacing S"),
                ("Lifter", r.BLifter, r.SLifter, "Lifter burden B", "Lifter spacing S"),
                ("RowNear", r.BRowNear, r.SRowNear, "Row-nearest-contour burden B", "Row-nearest-contour spacing S"),
                ("Stoping", r.BStoping, r.SStoping, "Stoping burden B", "Stoping spacing S"),
            ];
        foreach (var (zone, oracleB, oracleS, bTrace, sTrace) in zones)
        {
            List<string> notes = [];
            bool zoneFail = false;
            bool anyFound = false;
            if (bTrace is not null && TryTrace(d, bTrace, out double appliedB))
            {
                anyFound = true;
                double dev = oracleB > 0 ? Math.Abs(appliedB - oracleB) / oracleB : 0;
                if (dev > 0.05) zoneFail = true;
                notes.Add($"B: applied={appliedB:F2} oracle={oracleB:F2} ({dev:P0})");
            }
            if (sTrace is not null && TryTrace(d, sTrace, out double appliedS))
            {
                anyFound = true;
                double dev = oracleS > 0 ? Math.Abs(appliedS - oracleS) / oracleS : 0;
                if (dev > 0.05) zoneFail = true;
                notes.Add($"S: applied={appliedS:F2} oracle={oracleS:F2} ({dev:P0})");
            }
            Add("B", $"B1-{zone}", !anyFound ? "N/A" : zoneFail ? "FAIL" : "PASS", anyFound ? string.Join("; ", notes) : "trace item not found for this zone/cut combination");
        }

        if (r.Parallel)
        {
            bool haveSupplied = TryTrace(d, "Supplied relief-hole area", out double suppliedArea);
            bool b2 = !haveSupplied || suppliedArea >= r.ReliefAreaReqCm2 - 0.5;
            Add("B", "B2", !haveSupplied ? "N/A" : b2 ? "PASS" : "FAIL", haveSupplied ? $"supplied={suppliedArea:F0} cm2, required={r.ReliefAreaReqCm2:F0} cm2" : "trace item not found");
        }
        else
        {
            Add("B", "B2", "N/A", "parallel-cut-only check (relief holes)");
        }

        // R6: the charging mode is the stemming authority. Cut string charges retain their
        // method stem. On the NTNU (parallel) path, every non-cut zone follows NTNU 2A-05 sec. 4.2
        // (UL = 0.1*lh invert/lifter, UL = 0.3*lh stoping/easers/wall/contour) - ENG-11. The V-cut
        // path is unaffected and still follows DoED Table 3-26/27 burden fractions.
        TryTrace(d, "Lifter burden B", out double stemBLifter);
        TryTrace(d, "Stoping burden B", out double stemBStoping);
        TryTrace(d, "Row-nearest-contour burden B", out double stemBRowNear);
        TryTrace(d, "Contour burden B", out double stemBContour);
        double ExpectedStem(BlastHole h) => (r.Parallel, h.Group) switch
        {
            (_, HoleGroupType.Cut) => r.Parallel ? 0.1 * r.L : 10.0 * dMeters,
            (true, HoleGroupType.Lifter) => 0.1 * h.Length,
            (true, HoleGroupType.Stoping) => 0.3 * h.Length,
            (true, HoleGroupType.Auxiliary) => 0.3 * h.Length,
            (true, HoleGroupType.Contour) => 0.3 * h.Length,
            (false, HoleGroupType.Lifter) => 0.2 * stemBLifter,
            (false, HoleGroupType.Stoping) => 0.5 * stemBStoping,
            (false, HoleGroupType.Auxiliary) when h.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase) => 0.5 * stemBRowNear,
            (false, HoleGroupType.Auxiliary) => 0.5 * stemBStoping,
            (false, HoleGroupType.Contour) when input.ContourChargingMode == ContourChargingMode.DoedPractice => 0.5 * stemBContour,
            (false, HoleGroupType.Contour) => 10.0 * dMeters,
            _ => 0
        };
        List<BlastHole> badStems = [.. charged.Where(h => Math.Abs(h.StemLength - ExpectedStem(h)) > 0.03)];
        bool b3 = badStems.Count == 0;
        Add("B", "B3", b3 ? "PASS" : "FAIL",
            b3 ? "mode-aware stems match engine authority (cut method + DoED/contour mode)" :
            $"{badStems.Count} stem mismatch(es); first {badStems[0].HoleId} applied={badStems[0].StemLength:F2} expected={ExpectedStem(badStems[0]):F2} m");

        // ENG-4/ENG-1 (user-approved 2026-09-24): NTNU cut charge concentration is now the full
        // cartridge-column qf (uniform over the charged length, 2A-05 sec. 3.21/Table 6.1), not
        // max(Lee Eq.3, Fauske 0.90 kg/m). Lee Eq.3/Fauske are still reported for reference only.
        if (r.Parallel && r.CutQLeeEq3 is double eq3)
        {
            bool haveCutQ = TryTrace(d, "Cut charge concentration", out double qCut);
            bool haveQf = TryTrace(d, "Available fully coupled cartridge concentration qf", out double qf);
            if (haveCutQ && haveQf)
            {
                double fauske = r.CutQFauske ?? 0.9;
                string status = Math.Abs(qCut - qf) <= 0.02 ? "PASS" : "FAIL";
                string note = $"applied={qCut:F2} kg/m, expected qf={qf:F2} kg/m (full cartridge-column, 2A-05 sec. 3.21/Table 6.1); Lee eq3={eq3:F2}, Fauske={fauske:F2} (reference only)";
                Add("B", "B4", status, note);
            }
            else
            {
                Add("B", "B4", "N/A", "trace item not found");
            }
        }
        else
        {
            Add("B", "B4", "N/A", "parallel-cut-only check");
        }

        if (!r.Parallel && r.VCutPlaneBurden is double plane)
        {
            bool havePlane = TryTrace(d, "V-plane cut burden", out double appliedPlane);
            bool b5 = !havePlane || (plane > 0 && Math.Abs(appliedPlane - plane) / plane <= 0.15);
            Add("B", "B5", !havePlane ? "N/A" : b5 ? "PASS" : "FAIL", havePlane ? $"applied={appliedPlane:F2} oracle={plane:F2} (+/-15%)" : "trace item not found");
        }
        else
        {
            Add("B", "B5", "N/A", "V-cut-only check");
        }

        double expectedAdvance = r.Parallel ? NtnuPullFactorOracle(d.Input.HoleDiameter) * r.L : 0.95 * r.L;
        bool b6 = Math.Abs(d.Input.Advance - expectedAdvance) <= 0.15 || d.Input.Advance <= expectedAdvance + 1e-6;
        Add("B", "B6", b6 ? "PASS" : "FAIL", $"applied advance={d.Input.Advance:F2} m, {(r.Parallel ? NtnuPullFactorOracle(d.Input.HoleDiameter).ToString("0.###") : "0.95")}*L(oracle)={expectedAdvance:F2} m");

        // ---- C. Charging & energy (FAIL) ----
        // FABLE5 S1c (2026-07-17 owner decision): DoED Table 6-9 is an explosive-quantity-
        // ESTIMATION guideline, not a blast design standard, so it no longer sets this band -
        // PRIMARY is now the NTNU envelope (parallel, +/-25%) or the V-cut field/design anchor
        // (V-cut, +/-30%), matching SpecificChargeTargetCalculator's own hierarchy exactly.
        // DoED is traced below for visibility only and never turns a FAIL into a WARN anymore -
        // the old ">5 kg/m3 table corner" WARN carve-out was specific to DoED's own band and is
        // retired with it. Per S1c's own brief: genuine misses against the new primary band
        // (expected on some high-demand/large-face parallel scenarios) are reported as FAIL, not
        // softened.
        //
        // Merge note 2026-08-23: a same-day parallel session (2026-08-22) independently found
        // this same C1-vs-DoED category error and, not knowing this branch (S1c) already fixed
        // it at the source, demoted C1 to WARN-only as a band-aid instead
        // (AUDIT_2026-08-22_OPUS_FRESH_REVIEW.md finding N4). That demotion is superseded by
        // this proper fix - the underlying target is now legitimate, so restoring C1 to FAIL is
        // correct, not a regression.
        bool c1 = d.SpecificCharge >= r.ScBandLo - 1e-6 && d.SpecificCharge <= r.ScBandHi + 1e-6;
        // S9 (e) 2026-09-04: the primary SC band is only meaningful inside the published area
        // domain of the anchor it is built from - the NTNU envelope's 10-120 m2 range on the
        // parallel path (oracle clamps a=min(max(area,10),120)), and the FR-01 anchor's own
        // ~45.65 m2 on the V-cut path (vcut_field_target returns the FR-01 value FLAT below that,
        // it does not scale up as the face shrinks). A miss outside that domain is a
        // band-extrapolation artifact, not an engine defect, so it is reported WARN, not FAIL.
        // In-domain misses stay FAIL - those are the genuine residual (N1(b) / S6). Same idea
        // the oracle already uses for kbl_validity='EXTRAPOLATED'.
        const double ntnuDomLo = 10.0, ntnuDomHi = 120.0, vcutAnchorArea = 23.171; // ENG-12: smallest real V-cut anchor (FR-02)
        string scDomain = r.Parallel
            ? (r.Area < ntnuDomLo ? "BELOW_ENVELOPE_DOMAIN" : r.Area > ntnuDomHi ? "ABOVE_ENVELOPE_DOMAIN" : "IN_DOMAIN")
            : (r.Area < vcutAnchorArea ? "BELOW_ANCHOR_DOMAIN" : "IN_DOMAIN");
        string c1Status = c1 ? "PASS" : scDomain == "IN_DOMAIN" ? "FAIL" : "WARN";
        Add("C", "C1", c1Status,
            $"SC={d.SpecificCharge:F2} kg/m3, {r.ScPrimarySource} band [{r.ScBandLo:F2},{r.ScBandHi:F2}] (target {r.ScTargetPrimary:F2}); "
            + $"area {r.Area:F1} m2 {scDomain}; DoED Table 6-9 reference {r.ScTargetDoed:F2} kg/m3 (WARN-only, not this band)");

        double c2Dev = r.ScNtnuCheck > 0 ? Math.Abs(d.SpecificCharge - r.ScNtnuCheck) / r.ScNtnuCheck : 0;
        Add("C", "C2", c2Dev <= 0.25 ? "PASS" : "WARN", $"SC={d.SpecificCharge:F2}, NTNU envelope target={r.ScNtnuCheck:F2} ({c2Dev:P0}, WARN-only)");

        if (r.Parallel && TryTrace(d, "Cut charge concentration", out double tracedCutQ))
        {
            List<BlastHole> cutHoles = [.. holes.Where(h => h.Group == HoleGroupType.Cut && !h.IsEmpty && h.Length - h.StemLength > 0.01)];
            double appliedAvg = cutHoles.Count == 0 ? 0 : cutHoles.Average(h => h.ChargeKg / (h.Length - h.StemLength));
            double c3Dev = tracedCutQ > 0 ? Math.Abs(appliedAvg - tracedCutQ) / tracedCutQ : 0;
            Add("C", "C3", cutHoles.Count == 0 || c3Dev <= 0.02 ? "PASS" : "FAIL", $"traced={tracedCutQ:F2} kg/m, applied avg={appliedAvg:F2} kg/m ({c3Dev:P1})");
        }
        else
        {
            Add("C", "C3", "N/A", "cut-charge trace not applicable/found for this scenario");
        }

        bool c4 = charged.Count == 0 || charged.All(h => h.ChargeKg > 0);
        Add("C", "C4", c4 ? "PASS" : "FAIL", "every charged hole has ChargeKg > 0");

        List<BlastHole> empties2 = [.. holes.Where(h => h.IsEmpty)];
        bool c5 = empties2.All(h => h.ChargeKg == 0);
        Add("C", "C5", c5 ? "PASS" : "FAIL", "every empty/relief hole has ChargeKg == 0");

        // ENG-18 / A10: NTNU 2A-05 sec. 3.2 / 6.12 - expansion ratio R >= 1.8 for the first two cut intervals.
        if (r.Parallel)
        {
            bool haveR1 = TryTrace(d, "Cut expansion R1", out double rExp1);
            bool haveR2 = TryTrace(d, "Cut expansion R2", out double rExp2);
            if (!haveR1)
            {
                Add("A", "A10", "N/A", "no expansion ratio traced (no relief holes in this design)");
            }
            else
            {
                double rMin = haveR2 ? Math.Min(rExp1, rExp2) : rExp1;
                Add("A", "A10", rMin >= 1.8 - 1e-6 ? "PASS" : "FAIL",
                    $"cut expansion ratio R1={rExp1:F2}, R2={(haveR2 ? rExp2.ToString("F2") : "n/a")} (minimum 1.80)");
            }
        }
        else
        {
            Add("A", "A10", "N/A", "parallel-cut-only check");
        }

        // ---- D. Initiation (FAIL) ----
        double AvgDelay(IEnumerable<BlastHole> zone) => zone.Where(h => !h.IsEmpty).Select(h => (double)h.DelayNumber).DefaultIfEmpty(double.NaN).Average();
        double dCut = AvgDelay(holes.Where(h => h.Group == HoleGroupType.Cut));
        double dEarlyAux = AvgDelay(holes.Where(h => h.Group == HoleGroupType.Auxiliary && !h.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase)));
        double dStope = AvgDelay(holes.Where(h => h.Group == HoleGroupType.Stoping));
        double dRowNear = AvgDelay(holes.Where(h => h.Group == HoleGroupType.Auxiliary && h.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase)));
        double dContour = AvgDelay(holes.Where(h => h.Group == HoleGroupType.Contour));
        double dLifter = AvgDelay(holes.Where(h => h.Group == HoleGroupType.Lifter));
        List<double> ordered = [dCut, dEarlyAux, dStope, dRowNear, dContour, dLifter];
        List<double> present = [.. ordered.Where(v => !double.IsNaN(v))];
        bool d1 = present.Count < 2 || present.Zip(present.Skip(1), (a, b) => a <= b + 1e-6).All(ok => ok);
        Add("D", "D1", d1 ? "PASS" : "FAIL", $"avg delay cut={dCut:F1} easer={dEarlyAux:F1} stoping={dStope:F1} rownear={dRowNear:F1} contour={dContour:F1} lifter={dLifter:F1}");

        bool d2 = charged.Count == 0 || charged.All(h => h.DelayNumber > 0 || !string.IsNullOrWhiteSpace(h.DetonatorLabel));
        Add("D", "D2", d2 ? "PASS" : "FAIL", "every charged hole has a delay interval and/or detonator label");

        Dictionary<int, double> perDelay = charged.GroupBy(h => h.DelayNumber).ToDictionary(g => g.Key, g => g.Sum(h => h.ChargeKg));
        bool d3 = input.MaxChargePerDelay <= 0 || perDelay.Values.All(v => v <= input.MaxChargePerDelay + 0.5);
        Add("D", "D3", d3 ? "PASS" : "FAIL", $"max charge/delay observed={(perDelay.Count == 0 ? 0 : perDelay.Values.Max()):F1} kg, limit={input.MaxChargePerDelay:F1} kg");

        int contourIntervals = holes.Where(h => h.Group == HoleGroupType.Contour && !h.IsEmpty).Select(h => h.DelayNumber).Distinct().Count();
        bool tracedContourSplit = TryTrace(d, "Contour delay interval count", out double tracedContourIntervals) &&
                                  Math.Abs(tracedContourIntervals - contourIntervals) < 0.1;
        bool d4 = contour.Count == 0 || contourIntervals <= 2 || tracedContourSplit;
        Add("D", "D4", d4 ? "PASS" : "FAIL", $"distinct contour delay intervals = {contourIntervals}; " +
            (contourIntervals <= 2 ? "wall/crown base plan" : tracedContourSplit ? "max-charge split explicitly traced" : "untraced split"));

        bool d5 = quality.SingleHoleProductionIntervalCount == 0 && quality.MaxAdjacentProductionIntervalChargeRatio <= 4.0 + 1e-6;
        Add("D", "D5", d5 ? "PASS" : "FAIL",
            $"single-hole production intervals={quality.SingleHoleProductionIntervalCount}; " +
            $"max adjacent production-interval charge ratio={quality.MaxAdjacentProductionIntervalChargeRatio:F2} (limit 4.0)");

        // ENG-17 / ENG-22 / D6: NTNU incremental cut - stages 1 and 2 fire one hole per interval (Sandvik p.225; 2A-05 Fig. 5.1).
        if (r.Parallel)
        {
            List<BlastHole> q12 = [.. holes.Where(h => h.Group == HoleGroupType.Cut && !h.IsEmpty &&
                (h.Remarks.StartsWith("NTNU incremental cut stage 1 ", StringComparison.OrdinalIgnoreCase) ||
                 h.Remarks.StartsWith("NTNU incremental cut stage 2 ", StringComparison.OrdinalIgnoreCase)))];
            int worstShare = q12.Count == 0 ? 0 : q12.GroupBy(h => h.DelayNumber).Max(g => g.Count());
            Add("D", "D6", worstShare <= 1 ? "PASS" : "FAIL",
                $"cut stage 1-2 holes={q12.Count}, max cut holes sharing one interval={worstShare} (limit 1)");
        }
        else
        {
            Add("D", "D6", "N/A", "parallel-cut-only check (V-cut pairs fire pairwise)");
        }

        // ---- E. Prediction sanity (WARN) ----
        double contourBurden = r.BContour;
        double e1Ratio = contourBurden > 0 ? d.PredictedOutcomes.Damage.ContourDamageRadiusM / contourBurden : 0;
        Add("E", "E1", e1Ratio < 1.2 ? "PASS" : "WARN", $"contour damage radius / contour burden = {e1Ratio:F2} (limit 1.2)");

        double independentPpv = input.PpvSiteConstantK > 0 && input.VibrationDistance > 0 && d.MaxChargePerDelayActual > 0 && input.PpvAttenuationAlpha > 0
            ? input.PpvSiteConstantK * Math.Pow(input.VibrationDistance / Math.Sqrt(d.MaxChargePerDelayActual), -input.PpvAttenuationAlpha)
            : d.PpvEstimate;
        double e2Dev = independentPpv > 0 ? Math.Abs(d.PpvEstimate - independentPpv) / independentPpv : 0;
        Add("E", "E2", e2Dev <= 0.05 ? "PASS" : "WARN", $"design PPV={d.PpvEstimate:F1}, independent recompute={independentPpv:F1} mm/s ({e2Dev:P0})");

        // ---- F. Reference anchors (WARN at +-25%, FAIL at +-40%) ----
        var nearest = Refs
            .Where(rr => rr.Cut is null || rr.Cut.Equals(r.Cut, StringComparison.OrdinalIgnoreCase))
            .Select(rr => (Ref: rr, Score: (rr.Area is double a ? Math.Abs(a - r.Area) / Math.Max(1, r.Area) : 0.5) + (rr.Class == r.RockClass ? 0 : 0.3)))
            .OrderBy(x => x.Score)
            .FirstOrDefault();
        if (nearest.Ref.Name is not null)
        {
            double holesDev = Math.Abs(d.TotalHoles - nearest.Ref.Holes) / (double)nearest.Ref.Holes;
            double scDev = Math.Abs(d.SpecificCharge - nearest.Ref.Sc) / nearest.Ref.Sc;
            double worst = Math.Max(holesDev, scDev);
            string status = worst > 0.25 ? "WARN" : "PASS";
            Add("F", "F1", status, $"nearest ref={nearest.Ref.Name} (holes {nearest.Ref.Holes}, SC {nearest.Ref.Sc:F2}); this design holes={d.TotalHoles} ({holesDev:P0}), SC={d.SpecificCharge:F2} ({scDev:P0})");
            // VAL-8 shadow: same quantity as F1, +/-40 % would-fail band. Not gating.
            AddShadow("F", "F1F", ShadowChecks.F1F(worst, $"nearest ref={nearest.Ref.Name} (holes {nearest.Ref.Holes}, SC {nearest.Ref.Sc:F2}); this design holes={d.TotalHoles} ({holesDev:P0}), SC={d.SpecificCharge:F2} ({scDev:P0})"));
        }
        else
        {
            Add("F", "F1", "N/A", "no comparable reference round found");
            AddShadow("F", "F1F", new ShadowChecks.Decision(ShadowChecks.Band.NotApplicable, "no comparable reference round found", ShadowChecks.SourceF1F));
        }

        // ---- VAL-8 shadow checks (new ids, PASS/WARN/N/A only, never FAIL; see ShadowChecks.cs) ----
        AddShadow("B", "B6R", ShadowChecks.B6R(input.Advance, d.Input.Advance, d.Warnings.Any(w => w.Code is "W111" or "W112")));

        if (r.Parallel)
        {
            bool haveQ = TryTrace(d, "Cut charge concentration", out double shadowQCut);
            AddShadow("B", "B4P", ShadowChecks.B4P(haveQ ? shadowQCut : null, r.CutQLeeEq3, r.CutQFauske));
        }
        else
        {
            AddShadow("B", "B4P", new ShadowChecks.Decision(ShadowChecks.Band.NotApplicable, "parallel-cut-only check", ShadowChecks.SourceB4P));
        }

        // B1M: zone pitch measured from the charged collars = median nearest-neighbour distance among the zone's holes.
        // Contour and Lifter are single rings/rows, so that distance is the spacing S. RowNear and Stoping are fields,
        // where the nearest neighbour is the smaller of burden and spacing, so they compare with min(B, S).
        (string Zone, Func<BlastHole, bool> In, double Expected, string What)[] b1mZones =
        [
            ("Contour", h => h.Group == HoleGroupType.Contour, r.SContour, "S"),
            ("Lifter", h => h.Group == HoleGroupType.Lifter, r.SLifter, "S"),
            ("RowNear", h => h.Group == HoleGroupType.Auxiliary && h.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase), Math.Min(r.BRowNear, r.SRowNear), "min(B,S)"),
            ("Stoping", h => h.Group == HoleGroupType.Stoping, Math.Min(r.BStoping, r.SStoping), "min(B,S)"),
        ];
        foreach ((string zone, Func<BlastHole, bool> inZone, double expected, string what) in b1mZones)
        {
            List<(double X, double Y)> pts = [.. holes.Where(h => !h.IsEmpty && inZone(h)).Select(h => (h.X, h.Y))];
            AddShadow("B", $"B1M-{zone}", ShadowChecks.B1M(zone, pts, expected, what));
        }

        AddShadow("A", "A13", ShadowChecks.A13(ShadowChecks.CollarsOf(d, input)));

        return results;
    }

    private static CheckResult RegressionCheck(string id, (int Holes, double Sc) prior, (int Holes, double Sc) current)
    {
        double holesDev = prior.Holes == 0 ? 0 : Math.Abs(current.Holes - prior.Holes) / (double)prior.Holes;
        double scDev = prior.Sc == 0 ? 0 : Math.Abs(current.Sc - prior.Sc) / prior.Sc;
        bool drift = holesDev > 0.05 || scDev > 0.05;
        return new CheckResult(id, "G", BaselineDriftCheckId, drift ? "FAIL" : "PASS",
            $"baseline holes={prior.Holes} SC={prior.Sc:F2}; current holes={current.Holes} ({holesDev:P0}) SC={current.Sc:F2} ({scDev:P0})" +
            (drift ? " - unexplained drift; if intentional, the owner re-approves the baseline (--approve-baseline --reason)" : ""));
    }

    private static double Dist(BlastHole a, BlastHole b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>A11/A12 for a parallel-cut design (shared by the oracle matrix and the stress family).</summary>
    internal static List<CheckResult> CutValidityChecks(string id, BlastDesign d, DesignInput input)
    {
        List<CheckResult> res = [];
        bool haveA = TryTrace(d, "Cut: nearest charged-to-relief distance (in relief diameters)", out double aDg);
        bool haveBridge = TryTrace(d, "Cut: minimum rock bridge", out double bridge);
        bool haveEp = TryTrace(d, "Cut: drilling deviation at hole bottom E_p", out double ep);
        if (haveA && haveBridge && haveEp)
        {
            double aMinDg = input.HoleDiameter <= 52.0 ? 1.5 : 2.0;
            bool a11 = aDg >= aMinDg && bridge >= ep;
            res.Add(new CheckResult(id, "A", "A11", a11 ? "PASS" : "FAIL",
                $"charged-to-relief a/dg={aDg:F2} (minimum {aMinDg:F1}); rock bridge={bridge * 1000:F0} mm (minimum E_p={ep * 1000:F0} mm)"));
        }
        else
        {
            res.Add(new CheckResult(id, "A", "A11", "N/A", "cut validity trace entries not present"));
        }
        DesignWarning? w120 = d.Warnings.FirstOrDefault(w => w.Code == "W120");
        res.Add(new CheckResult(id, "A", "A12", w120 is null ? "PASS" : "FAIL", w120 is null ? "cut can open the round (no W120)" : w120.Message));
        return res;
    }

    internal static bool TryTrace(BlastDesign d, string item, out double value)
    {
        DesignTraceEntry? t = d.MethodTrace.FirstOrDefault(t => t.Item.Equals(item, StringComparison.OrdinalIgnoreCase));
        value = t?.Value ?? 0;
        return t is not null;
    }

    // ---------------------------------------------------------------------------------------
    // CSV / SVG / scorecard I/O
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// Splits one CSV data line respecting RFC4180 double-quote wrapping (fields that themselves
    /// contain a comma are wrapped by Python's csv.DictWriter as "..."; a naive Split(',') shifts
    /// every later column when such a field slips through - caught 2026-09-25, see
    /// DEFECT_LEDGER.md DEF-2, after an embedded comma in SC_primary_source corrupted SC_band_lo/hi
    /// for several scenarios). "" inside a quoted field is an escaped literal quote.
    /// </summary>
    private static string[] SplitCsvLine(string line)
    {
        List<string> fields = [];
        System.Text.StringBuilder cur = new();
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                    else inQuotes = false;
                }
                else cur.Append(ch);
            }
            else if (ch == '"') inQuotes = true;
            else if (ch == ',') { fields.Add(cur.ToString()); cur.Clear(); }
            else cur.Append(ch);
        }
        fields.Add(cur.ToString());
        return [.. fields];
    }

    private static List<OracleRow> ParseOracle(string path)
    {
        List<string> lines = [.. File.ReadLines(path)];
        string[] header = SplitCsvLine(lines[0]);
        int Idx(string name) => Array.IndexOf(header, name);
        List<OracleRow> rows = [];
        for (int i = 1; i < lines.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            string[] c = SplitCsvLine(lines[i]);
            double D(string name) => double.TryParse(c[Idx(name)], NumberStyles.Any, CultureInfo.InvariantCulture, out double v) ? v : 0;
            double? DN(string name) => double.TryParse(c[Idx(name)], NumberStyles.Any, CultureInfo.InvariantCulture, out double v) ? v : null;
            string S(string name) => c[Idx(name)];
            OracleRow row = new(
                S("shape"), D("W"), D("H"), D("area"), (int)D("rock_class"), S("spr"), S("cut"),
                D("advance"), D("L"), D("kbl"),
                D("B_contour"), D("S_contour"), D("B_lifter"), D("S_lifter"),
                D("B_rownear"), D("S_rownear"), D("B_stoping"), D("S_stoping"),
                D("relief_area_req_cm2"), D("SC_target_DoED"), D("SC_target_primary"), S("SC_primary_source"), D("SC_band_lo"), D("SC_band_hi"), D("SC_ntnu_check"),
                (int)D("holes_est"), (int)D("holes_lo"), (int)D("holes_hi"),
                DN("cut_q_lee_eq3"), DN("cut_q_fauske"), DN("vcut_plane_burden"), S("vcut_apex_deg"), S("kbl_validity"));
            // Harness assertion (2026-09-25, DEF-2 fix): the oracle's own band must be numerically
            // sane - lower bound strictly positive and the target strictly inside [lower, upper] -
            // for every scenario the oracle emits a primary target for. A CSV-parsing regression
            // (column shift from an unquoted/mis-split field) or an oracle.py bug that emits a
            // degenerate band must fail loudly here, not silently corrupt C1 pass/fail counts.
            if (row.ScTargetPrimary > 0)
            {
                if (!(row.ScBandLo > 0 && row.ScBandLo < row.ScTargetPrimary && row.ScTargetPrimary < row.ScBandHi))
                {
                    throw new InvalidOperationException(
                        $"verify-matrix: oracle row '{row.Id}' has a malformed SC band - lower={row.ScBandLo:0.###}, target={row.ScTargetPrimary:0.###}, upper={row.ScBandHi:0.###} " +
                        "(expected 0 < lower < target < upper). This usually means expected_oracle.csv has a CSV-quoting/column-shift problem (check SC_primary_source for embedded commas) - " +
                        "re-run verification/oracle.py and inspect the row before trusting any matrix result.");
                }
            }
            rows.Add(row);
        }
        return rows;
    }

    private static void WriteMatrixCsv(string path, List<CheckResult> results)
    {
        using StreamWriter w = new(path, append: false);
        w.WriteLine("scenario_id,category,check_id,status,detail");
        foreach (CheckResult r in results)
        {
            w.WriteLine($"{Csv(r.ScenarioId)},{Csv(r.Category)},{Csv(r.CheckId)},{Csv(r.Status)},{Csv(r.Detail)}");
        }
    }

    private static string Csv(string v) => v.Contains(',') || v.Contains('"') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;

    private static void WriteBaseline(string path, Dictionary<string, (int Holes, double Sc)> current)
    {
        using StreamWriter w = new(path, append: false);
        w.WriteLine("scenario_id,holes,sc");
        foreach (var (id, (holes, sc)) in current.OrderBy(kv => kv.Key))
        {
            w.WriteLine($"{Csv(id)},{holes},{sc.ToString("F3", CultureInfo.InvariantCulture)}");
        }
    }

    private static Dictionary<string, (int Holes, double Sc)> LoadBaseline(string path)
    {
        Dictionary<string, (int Holes, double Sc)> result = [];
        foreach (string line in File.ReadLines(path).Skip(1))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            string[] c = line.Split(',');
            if (c.Length < 3) continue;
            result[c[0]] = (int.Parse(c[1], CultureInfo.InvariantCulture), double.Parse(c[2], CultureInfo.InvariantCulture));
        }
        return result;
    }

    private static void WriteScorecard(string path, List<CheckResult> all, int scenarioCount)
    {
        using StreamWriter w = new(path, append: false);
        w.WriteLine("# Blast Pattern Verification System — Scorecard");
        w.WriteLine();
        w.WriteLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm}. Scenarios: {scenarioCount}. Total checks: {all.Count}.");
        w.WriteLine();
        w.WriteLine($"PASS={all.Count(c => c.Status == "PASS")} WARN={all.Count(c => c.Status == "WARN")} " +
            $"FAIL={all.Count(c => c.Status == "FAIL")} N/A={all.Count(c => c.Status == "N/A")}");
        w.WriteLine();
        w.WriteLine("## Totals by check");
        w.WriteLine();
        w.WriteLine("| Check | PASS | WARN | FAIL | N/A |");
        w.WriteLine("|---|---|---|---|---|");
        foreach (string checkId in all.Select(c => c.CheckId).Distinct().OrderBy(x => x))
        {
            List<CheckResult> forCheck = [.. all.Where(c => c.CheckId == checkId)];
            w.WriteLine($"| {checkId}{(ShadowChecks.IsShadow(checkId) ? " (" + ShadowChecks.Tag + ")" : "")} | {forCheck.Count(c => c.Status == "PASS")} | {forCheck.Count(c => c.Status == "WARN")} | " +
                $"{forCheck.Count(c => c.Status == "FAIL")} | {forCheck.Count(c => c.Status == "N/A")} |");
        }
        w.WriteLine();
        w.WriteLine("Legend: check ids marked \"" + ShadowChecks.Tag + "\" are measure-first shadow checks. They are PASS / WARN / N/A only; a WARN whose detail starts with \"WOULD-FAIL: \" would be a FAIL under the lead's threshold. They never change the FAIL count or the exit code.");
        w.WriteLine();
        w.WriteLine("## Worst-offender scenarios (most FAILs first)");
        w.WriteLine();
        w.WriteLine("| Scenario | FAIL | WARN |");
        w.WriteLine("|---|---|---|");
        foreach (var g in all.GroupBy(c => c.ScenarioId)
            .Select(g => (Id: g.Key, Fail: g.Count(c => c.Status == "FAIL"), Warn: g.Count(c => c.Status == "WARN")))
            .Where(x => x.Fail > 0 || x.Warn > 0)
            .OrderByDescending(x => x.Fail).ThenByDescending(x => x.Warn)
            .Take(30))
        {
            w.WriteLine($"| {g.Id} | {g.Fail} | {g.Warn} |");
        }
        w.WriteLine();
        w.WriteLine("## All FAIL rows (detail)");
        w.WriteLine();
        foreach (CheckResult c in all.Where(c => c.Status == "FAIL"))
        {
            w.WriteLine($"- **{c.ScenarioId}** / {c.CheckId}: {c.Detail}");
        }
        w.WriteLine();
        w.WriteLine("## All WARN rows (detail)");
        w.WriteLine();
        foreach (CheckResult c in all.Where(c => c.Status == "WARN"))
        {
            w.WriteLine($"- **{c.ScenarioId}** / {c.CheckId}: {c.Detail}");
        }
    }

    private static void WriteSvg(string path, BlastDesign design)
    {
        List<BlastHole> holes = design.Pattern.Holes;
        if (holes.Count == 0)
        {
            File.WriteAllText(path, "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 100 100\"></svg>");
            return;
        }

        double minX = holes.Min(h => h.X), maxX = holes.Max(h => h.X);
        double minY = holes.Min(h => h.Y), maxY = holes.Max(h => h.Y);
        double pad = 0.5;
        double w = Math.Max(1, maxX - minX + 2 * pad), h = Math.Max(1, maxY - minY + 2 * pad);
        const double scale = 40.0;
        double px = w * scale, py = h * scale;

        System.Text.StringBuilder sb = new();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {px:F0} {py:F0}\">");
        sb.Append($"<rect width=\"{px:F0}\" height=\"{py:F0}\" fill=\"white\"/>");
        foreach (BlastHole hole in holes)
        {
            double sx = (hole.X - minX + pad) * scale;
            double sy = py - (hole.Y - minY + pad) * scale;
            string color = hole.Group switch
            {
                HoleGroupType.Cut => "#c53030",
                HoleGroupType.Empty => "#0084b4",
                HoleGroupType.Stoping => "#d2a400",
                HoleGroupType.Contour => "#289146",
                HoleGroupType.Lifter => "#305dbe",
                HoleGroupType.Auxiliary => "#804e9b",
                _ => "#888888"
            };
            sb.Append($"<circle cx=\"{sx:F1}\" cy=\"{sy:F1}\" r=\"3\" fill=\"{(hole.IsEmpty ? "white" : color)}\" stroke=\"{color}\" stroke-width=\"1.2\"/>");
        }
        sb.Append("</svg>");
        File.WriteAllText(path, sb.ToString());
    }
}
