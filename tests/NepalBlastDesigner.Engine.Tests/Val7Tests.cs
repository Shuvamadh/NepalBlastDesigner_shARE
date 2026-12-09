using System.Diagnostics;
using System.Globalization;

// VAL-7: tests of the harness itself. The matrix and its gates must not depend on the machine's
// culture, and an approval, a known-fail reference and a stale acceptance must behave as specified.
internal static class Val7Tests
{
    public static void ScenarioIdsAreCultureInvariantAndMatchBaselineKeys()
    {
        string root = VerifyMatrix.FindRepoRoot();
        CultureInfo original = CultureInfo.CurrentCulture;
        List<string> ids;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            ids = VerifyMatrix.OracleScenarioIds(root);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }

        HashSet<string> baselineKeys = VerifyMatrix.BaselineScenarioIds(root);
        Check.That(ids.Count > 0, "Expected oracle scenarios.");
        Check.That(!ids.Any(id => id.Contains(',')), "A scenario id contains a comma decimal.");
        string[] missing = [.. ids.Where(id => !baselineKeys.Contains(id))];
        Check.That(missing.Length == 0, $"Under de-DE {missing.Length} scenario id(s) do not match a baseline key, e.g. '{missing.FirstOrDefault()}'.");
        Check.That(ids.Distinct().Count() == baselineKeys.Count, $"Expected {baselineKeys.Count} distinct ids, got {ids.Distinct().Count()}.");
    }

    public static void ApproveBaselineRefusals()
    {
        Check.That(VerifyMatrix.ApproveBaselineRefusal(["--verify-matrix", "--approve-baseline"]) is not null, "No --reason must be refused.");
        Check.That(VerifyMatrix.ApproveBaselineRefusal(["--verify-matrix", "--approve-baseline", "--reason", "  "]) is not null, "A blank --reason must be refused.");
        Check.That(VerifyMatrix.ApproveBaselineRefusal(["--verify-matrix", "--approve-baseline", "--reason"]) is not null, "A --reason without text must be refused.");
        Check.That(VerifyMatrix.ApproveBaselineRefusal(["--verify-matrix", "--approve-baseline", "--reason", "x", "--filter", "A"]) is not null, "--filter must be refused.");
        Check.That(VerifyMatrix.ApproveBaselineRefusal(["--verify-matrix", "--approve-baseline", "--reason", "ENG-33 moved the cut"]) is null, "A reason alone passes this first stage.");
    }

    /// <summary>VAL-9: baseline drift alone does not stop an approval; any other unaccepted FAIL does.</summary>
    public static void ApprovalClearsOnlyBaselineDrift()
    {
        Dictionary<string, int> accepted = new() { ["C1"] = 31 };
        Check.That(VerifyMatrix.FailsBlockingApproval(new() { ["G1"] = 32, ["C1"] = 26 }, accepted) == 0, "Drift plus accepted FAILs must not block an approval.");
        Check.That(VerifyMatrix.FailsBlockingApproval(new() { ["G1"] = 32, ["C1"] = 33 }, accepted) == 2, "FAILs beyond the accepted count must block.");
        Check.That(VerifyMatrix.FailsBlockingApproval(new() { ["G1"] = 32, ["A3"] = 1 }, accepted) == 1, "An unaccepted FAIL of another check must block.");
    }

    public static void FailSetReferenceReportsNewAndFixed()
    {
        (string, string)[] reference = [("A1", "S1"), ("C1", "S2"), ("C1", "S3"), ("B7", "OtherRun")];
        (string, string)[] fails = [("C1", "S2"), ("C1", "S4"), ("C1", "S4")];
        (string, string)[] evaluated = [("A1", "S1"), ("C1", "S2"), ("C1", "S3"), ("C1", "S4")];
        (List<(string Check, string Scenario)> newPairs, List<(string Check, string Scenario)> fixedPairs) = VerifyMatrix.CompareFailSet(reference, fails, evaluated);
        Check.That(newPairs.Count == 1 && newPairs[0] == ("C1", "S4"), "Expected exactly C1/S4 as NEW (a duplicate counts once).");
        Check.That(fixedPairs.Count == 2 && fixedPairs.Contains(("A1", "S1")) && fixedPairs.Contains(("C1", "S3")), "Expected A1/S1 and C1/S3 as FIXED.");
        Check.That(!fixedPairs.Contains(("B7", "OtherRun")), "A pair whose scenario was not run is not FIXED.");
    }

    public static void StaleAcceptanceIsReported()
    {
        Dictionary<string, int> accepted = new() { ["C1"] = 31, ["A9"] = 2, ["B2"] = 1 };
        Dictionary<string, int> fails = new() { ["C1"] = 31, ["B2"] = 0 };
        List<string> lines = VerifyMatrix.StaleAcceptanceLines(accepted, fails);
        Check.That(lines.Count == 2 && lines[0].Contains("A9") && lines[1].Contains("B2"), $"Expected stale lines for A9 and B2 only, got {lines.Count}.");
    }

    public static void FilterThatMatchesNothingExits2AndListWorks()
    {
        (int code, _) = RunHarness("--filter", "zz_nothing_matches_zz");
        Check.That(code == 2, $"--filter matching nothing should exit 2, exited {code}.");
        (int listCode, string list) = RunHarness("--list");
        Check.That(listCode == 0, $"--list should exit 0, exited {listCode}.");
        Check.That(list.Contains("VAL-7:"), "--list should print the registered names, including this test.");
        (int missingCode, _) = RunHarness("--filter");
        Check.That(missingCode == 2, $"--filter without a value should exit 2, exited {missingCode}.");
    }

    private static (int ExitCode, string Output) RunHarness(params string[] args)
    {
        string dll = typeof(Val7Tests).Assembly.Location;
        ProcessStartInfo psi = new("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.ArgumentList.Add(dll);
        foreach (string a in args) psi.ArgumentList.Add(a);
        using Process p = Process.Start(psi)!;
        Task<string> stdout = p.StandardOutput.ReadToEndAsync();
        Task<string> stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(60_000)) { p.Kill(true); throw new InvalidOperationException("Harness child did not exit in 60 s."); }
        return (p.ExitCode, stdout.Result + stderr.Result);
    }
}
