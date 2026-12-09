// VAL-8: the shadow checks decide as specified and none of them can return FAIL.
internal static class Val8ShadowCheckTests
{
    private static void Expect(ShadowChecks.Decision d, ShadowChecks.Band band, string what)
    {
        Check.That(d.Band == band, $"{what}: expected {band}, got {d.Band}: {d.Detail}");
        string status = band switch { ShadowChecks.Band.Pass => "PASS", ShadowChecks.Band.NotApplicable => "N/A", _ => "WARN" };
        Check.That(d.Status == status, $"{what}: expected status {status}, got {d.Status}");
        Check.That(d.Status != "FAIL", $"{what}: a shadow check returned FAIL.");
        Check.That(d.Detail.StartsWith(ShadowChecks.WouldFailPrefix, StringComparison.Ordinal) == (band == ShadowChecks.Band.WouldFail),
            $"{what}: detail must start with \"WOULD-FAIL: \" exactly for a would-fail: {d.Detail}");
        Check.That(d.Detail.Contains(ShadowChecks.Tag) && d.Detail.Contains("source:"), $"{what}: detail lacks the shadow tag or the source text.");
    }

    public static void ShadowChecksNeverFail()
    {
        // B6R: shortfall beyond 0.05 m; announced -> WARN, unannounced -> WOULD-FAIL.
        Expect(ShadowChecks.B6R(3.0, 3.0, false), ShadowChecks.Band.Pass, "B6R full pull");
        Expect(ShadowChecks.B6R(3.0, 2.96, false), ShadowChecks.Band.Pass, "B6R inside the 0.05 m allowance");
        Expect(ShadowChecks.B6R(3.0, 3.2, false), ShadowChecks.Band.Pass, "B6R longer than requested");
        Expect(ShadowChecks.B6R(3.0, 2.5, true), ShadowChecks.Band.Warn, "B6R shortened and announced");
        Expect(ShadowChecks.B6R(3.0, 2.5, false), ShadowChecks.Band.WouldFail, "B6R shortened, not announced");
        Check.That(ShadowChecks.B6R(3.0, 2.5, false).Detail.Contains(ShadowChecks.SourceB6R), "B6R source text.");

        // F1F: 25 % warn, 40 % would-fail.
        Expect(ShadowChecks.F1F(0.10, "ref"), ShadowChecks.Band.Pass, "F1F 10 %");
        Expect(ShadowChecks.F1F(0.30, "ref"), ShadowChecks.Band.Warn, "F1F 30 %");
        Expect(ShadowChecks.F1F(0.55, "ref"), ShadowChecks.Band.WouldFail, "F1F 55 %");
        Check.That(ShadowChecks.F1F(0.55, "ref").Detail.Contains(ShadowChecks.SourceF1F), "F1F source text.");

        // B4P: published reference = max(Lee, Fauske).
        Expect(ShadowChecks.B4P(0.92, 0.80, 0.9), ShadowChecks.Band.Pass, "B4P within 25 %");
        Expect(ShadowChecks.B4P(1.20, 0.80, 0.9), ShadowChecks.Band.Warn, "B4P 33 % above");
        Expect(ShadowChecks.B4P(1.60, 0.80, 0.9), ShadowChecks.Band.WouldFail, "B4P 78 % above");
        Expect(ShadowChecks.B4P(0.92, null, null), ShadowChecks.Band.NotApplicable, "B4P no oracle value");
        Expect(ShadowChecks.B4P(null, 1.0, 0.9), ShadowChecks.Band.NotApplicable, "B4P no trace");

        // B1M: median nearest-neighbour of a row at 0.60 m pitch is 0.60 m; tolerance 5 %, would-fail above 8 %.
        List<(double X, double Y)> row = [(0, 0), (0.6, 0), (1.2, 0), (1.8, 0), (2.4, 0)];
        Check.That(Math.Abs(ShadowChecks.MedianNearestNeighbour(row) - 0.6) < 1e-9, "median nearest-neighbour of a 0.6 m row");
        Expect(ShadowChecks.B1M("Contour", row, 0.61, "S"), ShadowChecks.Band.Pass, "B1M 1.6 %");
        Expect(ShadowChecks.B1M("Contour", row, 0.64, "S"), ShadowChecks.Band.Warn, "B1M 6.3 %");
        Expect(ShadowChecks.B1M("Contour", row, 0.70, "S"), ShadowChecks.Band.WouldFail, "B1M 14 %");
        Expect(ShadowChecks.B1M("Contour", row[..2], 0.6, "S"), ShadowChecks.Band.NotApplicable, "B1M fewer than 3 holes");

        // A13: overlap of any pair, empty holes included. 45 mm and 102 mm: sum of radii 73.5 mm.
        List<(string, double, double, double)> clear = [("H1", 0, 0, 45), ("E1", 0.20, 0, 102), ("E2", 0.40, 0, 102)];
        Expect(ShadowChecks.A13(clear), ShadowChecks.Band.Pass, "A13 clear");
        List<(string, double, double, double)> tight = [("H1", 0, 0, 45), ("E1", 0.0735, 0, 102)];
        Expect(ShadowChecks.A13(tight), ShadowChecks.Band.Pass, "A13 exactly touching");
        List<(string, double, double, double)> overlap = [("H1", 0, 0, 45), ("E1", 0.20, 0, 102), ("E2", 0.25, 0, 102)];
        ShadowChecks.Decision a13 = ShadowChecks.A13(overlap);
        Expect(a13, ShadowChecks.Band.WouldFail, "A13 empty-empty overlap");
        Check.That(a13.Detail.Contains("E1 <-> E2") && a13.Detail.Contains("52.0 mm"), $"A13 must name the worst pair and the overlap in mm: {a13.Detail}");
        Expect(ShadowChecks.A13([("H1", 0, 0, 45)]), ShadowChecks.Band.NotApplicable, "A13 one hole");

        // No band maps to FAIL.
        foreach (ShadowChecks.Band b in Enum.GetValues<ShadowChecks.Band>())
            Check.That(new ShadowChecks.Decision(b, "x", "y").Status != "FAIL", $"Band {b} maps to FAIL.");
    }
}
