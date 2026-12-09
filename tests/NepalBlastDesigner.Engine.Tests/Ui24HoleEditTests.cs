using NepalBlastDesigner.Core;
using NepalBlastDesigner.Engine;

// UI-24: hole editing that can be trusted - parse and range rules, empty-hole charge, toe rule shared with the engine.
internal static class Ui24HoleEditTests
{
    private static IEnumerable<(string Label, BlastDesign Design)> Designs()
    {
        foreach (CutMethod cut in new[] { CutMethod.BurnParallel, CutMethod.Wedge })
        {
            yield return ($"horseshoe {cut}", DesignEngine.Calculate(TestInputs.Outcome(cut,
                cut == CutMethod.Wedge ? BlastDesignMethod.LangeforsKihlstrom : BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0)));
            yield return ($"compact D {cut}", DesignEngine.Calculate(TestInputs.Compact(cut)));
        }
    }

    /// <summary>One registered test (plan sec. 2 rule 6) that runs every UI-24 check; the first failure names itself.</summary>
    public static void RunAll()
    {
        StrictParseRejectsBlankTextAndNonFiniteNumbers();
        RangeChecksBlockImpossibleHoles();
        EveryGeneratedHoleValidatesAsItIs();
        EmptyHoleChargeIsNotSummed();
        EditPathUsesTheEnginesToe();
    }

    private static void StrictParseRejectsBlankTextAndNonFiniteNumbers()
    {
        foreach (string bad in new[] { "", "  ", "abc", "1.2.3", "NaN", "Infinity", "-Infinity", "1e999", "12 m" })
            Check.That(!HoleEditing.TryParseNumber(bad, out _), $"'{bad}' must not parse.");
        Check.That(HoleEditing.TryParseNumber(" 3.25 ", out double a) && a == 3.25, "3.25 must parse.");
        Check.That(HoleEditing.TryParseNumber("-0.5", out double b) && b == -0.5, "-0.5 must parse.");
    }

    private static HoleEditValues Good(BlastHole h) =>
        new(h.Group, h.X, h.Y, h.Length, h.Diameter, h.Angle, h.ChargeKg, h.StemLength, h.DelayNumber);

    private static void RangeChecksBlockImpossibleHoles()
    {
        BlastDesign d = DesignEngine.Calculate(TestInputs.Compact(CutMethod.BurnParallel));
        BlastHole h = d.Pattern.Holes.First(x => !x.IsEmpty && x.Group != HoleGroupType.Contour && x.Group != HoleGroupType.Lifter);
        HoleEditValues ok = Good(h);
        Check.That(HoleEditing.Validate(d.Input, ok, true).Count == 0, "A generated stoping hole must validate unchanged.");
        (string Name, HoleEditValues V)[] bad =
        [
            ("length 0", ok with { Length = 0 }),
            ("length NaN", ok with { Length = double.NaN }),
            ("length too long", ok with { Length = HoleEditing.MaxLengthM + 1 }),
            ("diameter 0", ok with { Diameter = 0 }),
            ("diameter Infinity", ok with { Diameter = double.PositiveInfinity }),
            ("stem longer than hole", ok with { StemLength = ok.Length + 0.1 }),
            ("negative stem", ok with { StemLength = -0.1 }),
            ("angle 90", ok with { Angle = 90 }),
            ("angle -120", ok with { Angle = -120 }),
            ("negative charge", ok with { ChargeKg = -1 }),
            ("fractional delay", ok with { DelayNumber = 2.5 }),
            ("negative delay", ok with { DelayNumber = -1 }),
            ("collar outside", ok with { X = d.Input.Width * 2, Y = 0 }),
            ("X NaN", ok with { X = double.NaN }),
        ];
        foreach ((string name, HoleEditValues v) in bad)
            Check.That(HoleEditing.Validate(d.Input, v, true).Count > 0, $"{name} must be rejected.");
        // Stem equal to the hole length and an unmoved collar are allowed.
        Check.That(HoleEditing.Validate(d.Input, ok with { StemLength = ok.Length }, true).Count == 0, "Stem equal to length is allowed.");
        Check.That(HoleEditing.Validate(d.Input, ok with { X = d.Input.Width * 2 }, false).Count == 0, "Collar is only checked when moved.");
    }

    private static void EveryGeneratedHoleValidatesAsItIs()
    {
        double maxAngle = 0, maxLength = 0, maxDelay = 0;
        foreach ((string label, BlastDesign d) in Designs())
            foreach (BlastHole h in d.Pattern.Holes)
            {
                maxAngle = Math.Max(maxAngle, Math.Abs(h.Angle));
                maxLength = Math.Max(maxLength, h.Length);
                maxDelay = Math.Max(maxDelay, h.DelayNumber);
                List<string> errors = HoleEditing.Validate(d.Input, Good(h), false);
                Check.That(errors.Count == 0, $"{label}: generated hole {h.HoleId} fails editor rules: {string.Join(" | ", errors)}");
            }
        Console.WriteLine($"    UI-24 ranges seen in generated holes: max |angle| {maxAngle:0.0} deg, max length {maxLength:0.00} m, max delay {maxDelay:0}.");
    }

    private static void EmptyHoleChargeIsNotSummed()
    {
        foreach ((string label, BlastDesign d) in Designs())
        {
            Check.That(d.Pattern.Holes.Where(h => h.IsEmpty).All(h => h.ChargeKg == 0), $"{label}: engine output must carry 0 kg on empty holes.");
            BlastDesign same = DesignTotals.Recalculate(d);
            Check.That(Math.Abs(same.TotalExplosiveKg - d.TotalExplosiveKg) < 1e-9 && Math.Abs(same.MaxChargePerDelayActual - d.MaxChargePerDelayActual) < 1e-9,
                $"{label}: totals moved on an unedited design.");
        }
        BlastDesign design = DesignEngine.Calculate(TestInputs.Compact(CutMethod.BurnParallel));
        BlastHole charged = design.Pattern.Holes.First(h => !h.IsEmpty && h.ChargeKg > 0);
        double before = design.TotalExplosiveKg;
        double removed = charged.ChargeKg;
        charged.Group = HoleGroupType.Empty; // as if the editor changed the group but left the charge in place
        BlastDesign after = DesignTotals.Recalculate(design);
        Check.That(Math.Abs(after.TotalExplosiveKg - (before - removed)) < 1e-9,
            $"A hole turned Empty must leave the total: {before:0.000} - {removed:0.000} expected, got {after.TotalExplosiveKg:0.000}.");
    }

    // The toe rule the UI used before UI-24 (MainForm.UpdateRealCoordinates): the toe moves sideways by L sin(angle) at the collar height.
    private static (double X, double Y) OldToe(BlastHole h) =>
        (Math.Round(h.X + h.Length * Math.Sin(h.Angle * Math.PI / 180.0), 3), h.Y);

    private static void EditPathUsesTheEnginesToe()
    {
        int checkedHoles = 0, oldRuleDiffers = 0;
        double worst = 0;
        string worstText = "";
        foreach ((string label, BlastDesign d) in Designs())
            foreach (BlastHole h in d.Pattern.Holes)
            {
                (double ox, double oy) = OldToe(h);
                double diff = Math.Max(Math.Abs(ox - h.BottomX), Math.Abs(oy - h.BottomY));
                if (diff > 1e-6)
                {
                    oldRuleDiffers++;
                    if (diff > worst)
                    {
                        worst = diff;
                        worstText = $"{label} {h.HoleId} ({h.Group}, X {h.X:0.000}, Y {h.Y:0.000}, L {h.Length:0.00}, angle {h.Angle:0.0}): engine toe ({h.BottomX:0.000}, {h.BottomY:0.000}) vs old UI rule ({ox:0.000}, {oy:0.000})";
                    }
                }

                BlastHole copy = new() { HoleId = h.HoleId, Group = h.Group, X = h.X, Y = h.Y, Length = h.Length, Angle = h.Angle };
                HoleEditing.UpdateCoordinates(d.Input, [copy]);
                Check.That(copy.BottomX == h.BottomX && copy.BottomY == h.BottomY && copy.BottomAdvance == h.BottomAdvance
                    && copy.RealX == h.RealX && copy.RealY == h.RealY && copy.RealZ == h.RealZ
                    && copy.BottomRealX == h.BottomRealX && copy.BottomRealY == h.BottomRealY && copy.BottomRealZ == h.BottomRealZ,
                    $"{label}: edit-path coordinates of {h.HoleId} differ from the engine's.");
                checkedHoles++;
            }
        Console.WriteLine($"    UI-24 toe: {checkedHoles} holes match the engine; the old UI rule differed on {oldRuleDiffers} of them (worst {worst:0.000} m).");
        Console.WriteLine($"    UI-24 toe, worst case: {worstText}");
        Check.That(oldRuleDiffers > 0, "Reproduction guard: the old rule was expected to differ for contour/lifter holes.");
    }
}
